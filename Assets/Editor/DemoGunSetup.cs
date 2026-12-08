using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Sets up the Punch / Gun combat modes in the Demo scene:
///   • converts the owner's Mixamo "Pistol Handgun Locomotion Pack" clips (idle, walk, run, walk/run backward,
///     strafe left/right, jump in place, running jump) to the Jammo rig: bone rotations for the bones Jammo has, the
///     hip bob scaled to Jammo's size with the forward drift removed (in place), paths under Armature.001;
///   • Animator: a full-body "GunLocomotion" layer (2D directional blend on GunX / GunZ + jump blend) and an
///     upper-body "GunUpperBody" layer (pistol hold, used while hovering);
///   • a blaster model built from simple shapes (Assets/Weapons), held in the right hand (GunSocket) with the muzzle
///     at its barrel tip and glowing energy parts;
///   • the bolt: a glowing cylinder (bright core + additive shell) with a hover-style trail (VFX_Trail); impacts and
///     the muzzle burst use the punch hit particles (VFX_Particle) through PlayerAttackEffects' shared helpers;
///   • player components, HUD mode label + crosshair, touch MODE button.
/// </summary>
public static class DemoGunSetup
{
    private const string DemoScene = "Assets/Scenes/Demo.unity";
    private const string Controller = "Assets/Animations/Player/PlayerAnimator.controller";
    private const string MaskPath = "Assets/Animations/Player/UpperBodyMask.mask";
    private const string Anim = "Assets/Animations/Player/";
    private const string W = "Assets/Weapons";
    private const string Sfx = "Assets/Audio/SFX/";
    private const string FontGuid = "8f586378b4e144a9851e7b34d9b748ee";
    private const float BlasterScale = 1.6f;

    // (source FBX in the pack, output clip, loop, trim start, trim end (s; 0 = whole), hips mode)
    private enum Hips { Bob, Fixed }
    private static readonly (string fbx, string name, bool loop, float t0, float t1, Hips hips)[] Pack =
    {
        ("pistol idle.fbx", "GunIdle_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol walk.fbx", "GunWalk_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol run.fbx", "GunRun_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol walk backward.fbx", "GunWalkBack_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol run backward.fbx", "GunRunBack_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol strafe.fbx", "GunStrafeLeft_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol strafe (2).fbx", "GunStrafeRight_Jammo", true, 0f, 0f, Hips.Bob),
        ("pistol jump.fbx", "GunJump_Jammo", false, 0.70f, 1.40f, Hips.Fixed),
        ("pistol jump (2).fbx", "GunJumpRun_Jammo", false, 0.05f, 0.65f, Hips.Fixed),
    };

    [MenuItem("Platformer3D/Demo/Set Up Punch and Gun Modes")]
    public static void Menu() => Debug.Log(Run());

    public static string Run()
    {
        var sb = new StringBuilder("DemoGunSetup\n");
        if (EditorSceneManager.GetActiveScene().isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        var scene = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
        var player = Object.FindAnyObjectByType<PlayerController>();
        var animator = player.GetComponentInChildren<Animator>();

        foreach (var f in new[] { W, W + "/Materials", W + "/Textures", W + "/Prefabs" })
            if (!AssetDatabase.IsValidFolder(f)) AssetDatabase.CreateFolder(Path.GetDirectoryName(f).Replace('\\', '/'), Path.GetFileName(f));
        RemoveObsolete(sb);

        var clips = ConvertPack(animator, sb);
        var mask = UpperBodyMask(animator, sb);
        AnimatorLayers(clips, mask, sb);

        var blaster = BlasterPrefab(sb);
        var bolt = BoltPrefab(sb);
        var impactSound = ImpactSoundPrefab(sb);
        sb.Append(SciFiFacilityAdditions.ConfigureAudioImport());

        var (gun, muzzle, light, energy) = AttachBlaster(player, animator, blaster, clips["GunIdle_Jammo"], sb);
        Components(player, animator, gun, muzzle, light, energy, bolt, impactSound, sb);
        Hud(player, sb);
        TouchButton(sb);

        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine($"  saved Demo={EditorSceneManager.SaveScene(scene)}");
        return sb.ToString();
    }

    private static void RemoveObsolete(StringBuilder sb)
    {
        // Assets from the first gun pass that the cylinder bolt / punch-style effects / pack clips replace.
        var removed = new List<string>();
        foreach (var p in new[] { W + "/Prefabs/LaserImpact.prefab", W + "/Materials/LaserCore.mat", W + "/Materials/LaserTrail.mat",
                                  W + "/Materials/LaserGlow.mat", W + "/Textures/LaserBeam.png", W + "/Textures/LaserGlow.png",
                                  Anim + "PistolIdle_Jammo.anim", Anim + "PistolStrafe_Jammo.anim", Anim + "PistolJump_Jammo.anim" })
            if (AssetDatabase.LoadMainAssetAtPath(p) != null && AssetDatabase.DeleteAsset(p)) removed.Add(Path.GetFileName(p));
        if (removed.Count > 0) sb.AppendLine("  removed first-pass assets (replaced): " + string.Join(", ", removed));
    }

    // ============================================================================ animation

    private static Dictionary<string, AnimationClip> ConvertPack(Animator animator, StringBuilder sb)
    {
        var rigPaths = new HashSet<string>();
        foreach (var t in animator.GetComponentsInChildren<Transform>(true))
            rigPaths.Add(AnimationUtility.CalculateTransformPath(t, animator.transform));
        var hips = animator.transform.Find("Armature.001/mixamorig:Hips");
        Vector3 rest = hips.localPosition;
        const float sourceHipHeight = 0.99f; // pack idle hip height (X Bot)
        float s = rest.y / sourceHipHeight;  // source metres -> Jammo hip units

        var result = new Dictionary<string, AnimationClip>();
        foreach (var p in Pack)
        {
            AnimationClip src = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Anim + p.fbx))
                if (o is AnimationClip c && !c.name.StartsWith("__preview")) src = c;
            if (src == null) { sb.AppendLine($"  WARNING: {p.fbx} has no clip"); continue; }
            float L = src.length;
            float t0 = p.t0, t1 = p.t1 > 0f ? Mathf.Min(p.t1, L) : L;
            bool trim = p.t0 > 0f || p.t1 > 0f;
            var dst = new AnimationClip { name = p.name, frameRate = src.frameRate };
            int kept = 0;
            foreach (var b in AnimationUtility.GetCurveBindings(src))
            {
                string path = "Armature.001/" + b.path;
                if (!rigPaths.Contains(path)) continue;
                bool rot = b.propertyName.StartsWith("m_LocalRotation");
                bool hipPos = b.propertyName.StartsWith("m_LocalPosition") && b.path == "mixamorig:Hips";
                if (!rot && !hipPos) continue;
                var curve = AnimationUtility.GetEditorCurve(src, b);
                if (trim) curve = Resample(curve, t0, t1, src.frameRate);
                if (hipPos) curve = HipCurve(curve, b.propertyName, p.hips, rest, s, t1 - t0);
                AnimationUtility.SetEditorCurve(dst, EditorCurveBinding.FloatCurve(path, typeof(Transform), b.propertyName), curve);
                kept++;
            }
            var settings = AnimationUtility.GetAnimationClipSettings(dst);
            settings.loopTime = p.loop;
            AnimationUtility.SetAnimationClipSettings(dst, settings);
            string outPath = Anim + p.name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
            if (existing != null) { EditorUtility.CopySerialized(dst, existing); dst = existing; }
            else AssetDatabase.CreateAsset(dst, outPath);
            result[p.name] = dst;
            sb.AppendLine($"  {outPath}: from '{p.fbx}'{(trim ? $" {t0:F2}-{t1:F2} s" : "")}, {kept} curves, {(p.loop ? "loop" : "once")}, hips {(p.hips == Hips.Bob ? "bob scaled x" + s.ToString("F4") + ", drift removed" : "fixed at rest")}");
        }
        AssetDatabase.SaveAssets();
        return result;
    }

    private static AnimationCurve Resample(AnimationCurve c, float t0, float t1, float fps)
    {
        var keys = new List<Keyframe>();
        int frames = Mathf.Max(1, Mathf.RoundToInt((t1 - t0) * fps));
        for (int i = 0; i <= frames; i++)
        {
            float t = t0 + (t1 - t0) * i / frames;
            keys.Add(new Keyframe(t - t0, c.Evaluate(t)));
        }
        var r = new AnimationCurve(keys.ToArray());
        for (int i = 0; i < r.length; i++) r.SmoothTangents(i, 0f);
        return r;
    }

    private static AnimationCurve HipCurve(AnimationCurve c, string prop, Hips mode, Vector3 rest, float s, float length)
    {
        char axis = prop[prop.Length - 1];
        float restV = axis == 'x' ? rest.x : axis == 'y' ? rest.y : rest.z;
        var keys = c.keys;
        if (keys.Length == 0) return c;
        float first = keys[0].value, last = keys[keys.Length - 1].value;
        float mean = 0f;
        foreach (var k in keys) mean += k.value;
        mean /= keys.Length;
        for (int i = 0; i < keys.Length; i++)
        {
            float v;
            if (mode == Hips.Fixed) v = restV;
            else if (axis == 'y') v = restV + (keys[i].value - mean) * s;                       // bob, at Jammo scale
            else
            {
                float drift = length > 0f ? Mathf.Lerp(first, last, keys[i].time / length) : first; // in place: no travel
                v = restV + (keys[i].value - drift) * s;                                        // sway kept
            }
            keys[i].value = v;
            keys[i].inTangent *= mode == Hips.Fixed ? 0f : s;
            keys[i].outTangent *= mode == Hips.Fixed ? 0f : s;
        }
        return new AnimationCurve(keys);
    }

    private static AvatarMask UpperBodyMask(Animator animator, StringBuilder sb)
    {
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(MaskPath);
        if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, MaskPath); }
        mask.transformCount = 0;
        mask.AddTransformPath(animator.transform, true);
        int on = 0;
        for (int i = 0; i < mask.transformCount; i++)
        {
            string p = mask.GetTransformPath(i);
            string leaf = p.Substring(p.LastIndexOf('/') + 1);
            bool upper = p.Contains("mixamorig:Spine") && leaf.StartsWith("mixamorig:");
            mask.SetTransformActive(i, upper);
            if (upper) on++;
        }
        EditorUtility.SetDirty(mask);
        AssetDatabase.SaveAssets();
        sb.AppendLine($"  {MaskPath}: {on} upper-body bones active (spine up), hips / legs / non-bone objects off");
        return mask;
    }

    private static void AnimatorLayers(Dictionary<string, AnimationClip> c, AvatarMask mask, StringBuilder sb)
    {
        var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(Controller);
        for (int i = ctrl.layers.Length - 1; i >= 0; i--)
            if (ctrl.layers[i].name == "GunUpperBody" || ctrl.layers[i].name == "GunLocomotion") ctrl.RemoveLayer(i);
        foreach (var n in new[] { "GunX", "GunZ" })
        {
            bool has = false;
            foreach (var p in ctrl.parameters) if (p.name == n) has = true;
            if (!has) ctrl.AddParameter(n, AnimatorControllerParameterType.Float);
        }

        // Full-body pistol locomotion.
        var sm = new AnimatorStateMachine { name = "GunLocomotion", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(sm, ctrl);
        var move = new BlendTree { name = "GunMove", blendType = BlendTreeType.FreeformDirectional2D, blendParameter = "GunX", blendParameterY = "GunZ", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(move, ctrl);
        move.AddChild(c["GunIdle_Jammo"], new Vector2(0f, 0f));
        move.AddChild(c["GunWalk_Jammo"], new Vector2(0f, 0.5f));
        move.AddChild(c["GunRun_Jammo"], new Vector2(0f, 1f));
        move.AddChild(c["GunWalkBack_Jammo"], new Vector2(0f, -0.5f));
        move.AddChild(c["GunRunBack_Jammo"], new Vector2(0f, -1f));
        move.AddChild(c["GunStrafeLeft_Jammo"], new Vector2(-0.5f, 0f));
        move.AddChild(c["GunStrafeRight_Jammo"], new Vector2(0.5f, 0f));
        move.AddChild(c["GunStrafeLeft_Jammo"], new Vector2(-1f, 0f));
        move.AddChild(c["GunStrafeRight_Jammo"], new Vector2(1f, 0f));
        var kids = move.children;
        kids[7].timeScale = kids[8].timeScale = 1.5f; // sprint strafe: no run-strafe clip, play the strafe faster
        move.children = kids;
        var air = new BlendTree { name = "GunAir", blendType = BlendTreeType.Simple1D, blendParameter = "Speed", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(air, ctrl);
        air.AddChild(c["GunJump_Jammo"], 0f);
        air.AddChild(c["GunJumpRun_Jammo"], 0.6f);
        var moveState = sm.AddState("GunMove", new Vector3(300f, 0f));
        moveState.motion = move;
        var airState = sm.AddState("GunAir", new Vector3(300f, 120f));
        airState.motion = air;
        sm.defaultState = moveState;
        var toAir = moveState.AddTransition(airState); toAir.hasExitTime = false; toAir.duration = 0.1f; toAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "Grounded");
        var toMove = airState.AddTransition(moveState); toMove.hasExitTime = false; toMove.duration = 0.12f; toMove.AddCondition(AnimatorConditionMode.If, 0f, "Grounded");
        ctrl.AddLayer(new AnimatorControllerLayer { name = "GunLocomotion", defaultWeight = 0f, blendingMode = AnimatorLayerBlendingMode.Override, stateMachine = sm });

        // Upper body only (hovering keeps the hover legs).
        var up = new AnimatorStateMachine { name = "GunUpperBody", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(up, ctrl);
        var hold = up.AddState("GunHold", new Vector3(300f, 0f));
        hold.motion = c["GunIdle_Jammo"];
        up.defaultState = hold;
        ctrl.AddLayer(new AnimatorControllerLayer { name = "GunUpperBody", defaultWeight = 0f, avatarMask = mask, blendingMode = AnimatorLayerBlendingMode.Override, stateMachine = up });
        EditorUtility.SetDirty(ctrl);
        AssetDatabase.SaveAssets();
        sb.AppendLine("  PlayerAnimator.controller: parameters GunX, GunZ; layer 'GunLocomotion' (full body, weight 0, Override): GunMove = 2D Freeform Directional on (GunX, GunZ): idle (0,0), walk (0,0.5), run (0,1), walk back (0,-0.5), run back (0,-1), strafe L/R (-+0.5,0), strafe L/R x1.5 (-+1,0); " +
                      "GunAir = 1D on Speed: jump in place (0), running jump (0.6); GunMove -> GunAir when not Grounded (0.1 s), back on landing (0.12 s). Layer 'GunUpperBody' (UpperBodyMask, weight 0): GunHold (pistol idle) for hovering. Base Layer untouched.");
    }

    // ============================================================================ models and effects

    private static Material LitMaterial(string path, Color color, float metallic, float smoothness)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material UnlitMaterial(string path, Color hdr)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", hdr);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>URP Unlit, transparent, additive (works on plain meshes, unlike the particle shader that needs vertex colours).</summary>
    private static Material AdditiveMaterial(string path, Color color)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null && m.shader.name != "Universal Render Pipeline/Unlit") { AssetDatabase.DeleteAsset(path); m = null; }
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 2f); // additive
        m.SetFloat("_Cull", 0f);
        m.SetColor("_BaseColor", color);
        BaseShaderGUI.SetMaterialKeywords(m);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>A part of the blaster: a primitive with no collider and no shadow casting into the hand.</summary>
    private static GameObject Part(Transform parent, string name, PrimitiveType type, Material mat, Vector3 pos, Vector3 scale, Vector3 euler)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    // Cylinder along local Z: Unity's cylinder is 2 m tall along Y with radius 0.5.
    private static GameObject Tube(Transform parent, string name, Material mat, Vector3 pos, float radius, float length) =>
        Part(parent, name, PrimitiveType.Cylinder, mat, pos, new Vector3(radius * 2f, length * 0.5f, radius * 2f), new Vector3(90f, 0f, 0f));

    private static GameObject BlasterPrefab(StringBuilder sb)
    {
        const string path = W + "/Prefabs/Blaster.prefab";
        var body = LitMaterial(W + "/Materials/Blaster_Body.mat", new Color(0.92f, 0.93f, 0.96f), 0.35f, 0.78f);
        var accent = LitMaterial(W + "/Materials/Blaster_Accent.mat", new Color(0.72f, 0.07f, 0.12f), 0.25f, 0.65f);
        var dark = LitMaterial(W + "/Materials/Blaster_Dark.mat", new Color(0.12f, 0.13f, 0.15f), 0.6f, 0.55f);
        var energy = UnlitMaterial(W + "/Materials/Blaster_Energy.mat", new Color(0.45f, 1.5f, 2.8f, 1f));
        AssetDatabase.SaveAssets();

        // Local frame: +Z = barrel direction, +Y = up, origin = where the fist closes around the grip.
        var root = new GameObject("Blaster").transform;
        Part(root, "Grip", PrimitiveType.Cube, dark, new Vector3(0f, -0.055f, -0.01f), new Vector3(0.04f, 0.12f, 0.05f), new Vector3(-12f, 0f, 0f));
        Part(root, "GripCap", PrimitiveType.Cube, accent, new Vector3(0f, -0.115f, -0.023f), new Vector3(0.046f, 0.016f, 0.056f), new Vector3(-12f, 0f, 0f));
        Part(root, "Frame", PrimitiveType.Cube, body, new Vector3(0f, 0.035f, 0.06f), new Vector3(0.058f, 0.068f, 0.2f), Vector3.zero);
        Part(root, "TopRail", PrimitiveType.Cube, accent, new Vector3(0f, 0.072f, 0.06f), new Vector3(0.03f, 0.008f, 0.18f), Vector3.zero);
        Part(root, "TriggerGuard", PrimitiveType.Cube, dark, new Vector3(0f, -0.012f, 0.035f), new Vector3(0.01f, 0.008f, 0.055f), Vector3.zero);
        Tube(root, "RearCap", accent, new Vector3(0f, 0.035f, -0.045f), 0.036f, 0.03f);
        Tube(root, "EnergyCell", energy, new Vector3(0f, 0.092f, 0.035f), 0.017f, 0.1f);
        Tube(root, "CellCapFront", dark, new Vector3(0f, 0.092f, 0.088f), 0.02f, 0.012f);
        Tube(root, "CellCapBack", dark, new Vector3(0f, 0.092f, -0.018f), 0.02f, 0.012f);
        Tube(root, "Barrel", dark, new Vector3(0f, 0.04f, 0.23f), 0.019f, 0.16f);
        for (int i = 0; i < 3; i++) Tube(root, "Coil_" + (i + 1), energy, new Vector3(0f, 0.04f, 0.18f + 0.035f * i), 0.03f, 0.01f);
        Tube(root, "MuzzleRing", accent, new Vector3(0f, 0.04f, 0.315f), 0.027f, 0.03f);
        Part(root, "FrontSight", PrimitiveType.Cube, accent, new Vector3(0f, 0.08f, 0.15f), new Vector3(0.008f, 0.02f, 0.02f), Vector3.zero);
        var tip = new GameObject("Muzzle").transform;
        tip.SetParent(root, false);
        tip.localPosition = new Vector3(0f, 0.04f, 0.335f);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, path);
        Object.DestroyImmediate(root.gameObject);
        sb.AppendLine($"  {path} (new, built from primitives; no colliders): Grip + GripCap, Frame + TopRail, TriggerGuard, RearCap, EnergyCell + caps, Barrel, 3 Coils, MuzzleRing, FrontSight; Muzzle point at the barrel tip (0, 0.04, 0.335). " +
                      "Materials Blaster_Body (white, URP Lit), Blaster_Accent (red), Blaster_Dark (dark metal), Blaster_Energy (URP Unlit HDR cyan 0.45/1.5/2.8). About 0.36 m long.");
        return prefab;
    }

    private static LaserBolt BoltPrefab(StringBuilder sb)
    {
        const string path = W + "/Prefabs/LaserBolt.prefab";
        var coreMat = UnlitMaterial(W + "/Materials/LaserBolt_Core.mat", new Color(0.85f, 2.2f, 4f, 1f));
        var glowMat = AdditiveMaterial(W + "/Materials/LaserBolt_Glow.mat", new Color(0.15f, 0.5f, 1.2f, 0.45f));
        var trailMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/VFX_Trail.mat");
        AssetDatabase.SaveAssets();

        var root = new GameObject("LaserBolt");
        var bolt = root.AddComponent<LaserBolt>();
        // Head at the origin, the cylinder trailing behind along -Z.
        var core = Tube(root.transform, "Core", coreMat, new Vector3(0f, 0f, -0.45f), 0.025f, 0.9f);
        var shell = Tube(root.transform, "Glow", glowMat, new Vector3(0f, 0f, -0.5f), 0.07f, 1.1f);
        foreach (var go in new[] { core, shell })
        {
            var r = go.GetComponent<MeshRenderer>();
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
        var trailGo = new GameObject("Trail");
        trailGo.transform.SetParent(root.transform, false);
        var tr = trailGo.AddComponent<TrailRenderer>();
        tr.emitting = false;
        tr.autodestruct = false;
        tr.minVertexDistance = 0.05f;
        tr.numCapVertices = 2;
        tr.alignment = LineAlignment.View;
        tr.textureMode = LineTextureMode.Stretch;
        tr.shadowCastingMode = ShadowCastingMode.Off;
        tr.receiveShadows = false;
        tr.lightProbeUsage = LightProbeUsage.Off;
        tr.sharedMaterial = trailMat;
        var so = new SerializedObject(bolt);
        var body = so.FindProperty("body");
        body.arraySize = 2;
        body.GetArrayElementAtIndex(0).objectReferenceValue = core.GetComponent<MeshRenderer>();
        body.GetArrayElementAtIndex(1).objectReferenceValue = shell.GetComponent<MeshRenderer>();
        so.FindProperty("trail").objectReferenceValue = tr;
        var style = so.FindProperty("trailStyle");
        style.FindPropertyRelative("duration").floatValue = 0.07f;
        style.FindPropertyRelative("width").floatValue = 0.1f;
        style.FindPropertyRelative("glow").floatValue = 2.5f;
        style.FindPropertyRelative("color").gradientValue = PlayerAttackEffects.FadeGradient(new Color(0.708f, 0.933f, 1f), new Color(0.35f, 0.85f, 1f));
        style.FindPropertyRelative("widthOverLength").animationCurveValue = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
        so.ApplyModifiedPropertiesWithoutUndo();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        sb.AppendLine($"  {path}: glowing cylinder - Core (0.05 m wide, 0.9 m long, LaserBolt_Core.mat: URP Unlit HDR 0.85/2.2/4.0) inside Glow (0.14 m wide, 1.1 m, LaserBolt_Glow.mat: URP Unlit transparent additive, two-sided, 0.15/0.5/1.2 a 0.45); " +
                      "Trail in the hover / punch trail style (VFX_Trail.mat, white-to-cyan fade, glow 2.5, width 0.1, 0.07 s); hit radius 0.06; no colliders or shadows");
        return prefab.GetComponent<LaserBolt>();
    }

    private static PooledEffect ImpactSoundPrefab(StringBuilder sb)
    {
        const string path = W + "/Prefabs/LaserImpactSound.prefab";
        var root = new GameObject("LaserImpactSound");
        var src = root.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 2f;
        src.maxDistance = 25f;
        src.dopplerLevel = 0f;
        src.volume = 0.55f;
        var fx = root.AddComponent<PooledEffect>();
        var so = new SerializedObject(fx);
        so.FindProperty("audioSource").objectReferenceValue = src;
        var cl = so.FindProperty("clips");
        cl.arraySize = 2;
        cl.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "laser_impact_01.wav");
        cl.GetArrayElementAtIndex(1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "laser_impact_02.wav");
        so.FindProperty("duration").floatValue = 0.4f;
        so.ApplyModifiedPropertiesWithoutUndo();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        sb.AppendLine($"  {path}: pooled impact sound (AudioSource 3D 2-25 m, laser_impact_01/02, 0.4 s)");
        return prefab.GetComponent<PooledEffect>();
    }

    // ============================================================================ player

    private static Transform FindBone(Transform root, string name)
    {
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
        return null;
    }

    private static (GameObject gun, Transform muzzle, Light light, Renderer[] energy) AttachBlaster(PlayerController player, Animator animator, GameObject blasterPrefab, AnimationClip holdClip, StringBuilder sb)
    {
        var hand = FindBone(animator.transform, "mixamorig:RightHand");
        var old = hand.Find("GunSocket");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        float handScale = hand.lossyScale.x;
        var socket = new GameObject("GunSocket").transform;
        socket.SetParent(hand, false);
        socket.localScale = Vector3.one / handScale; // cancel the rig's x28 bone scale: the gun works in metres

        // Hold pose: sample the pistol idle on a copy, put the gun in the right fist pointing straight ahead.
        var preview = EditorSceneManager.NewPreviewScene();
        var copy = Object.Instantiate(player.gameObject);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copy, preview);
        copy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        holdClip.SampleAnimation(copy, holdClip.length * 0.5f);
        var cHand = FindBone(copy.transform, "mixamorig:RightHand");
        var cMiddle = FindBone(copy.transform, "mixamorig:RightHandMiddle1");
        Vector3 fist = Vector3.Lerp(cHand.position, cMiddle.position, 0.55f);
        Quaternion gunRot = Quaternion.LookRotation(Vector3.forward, Vector3.up);
        Vector3 localPos = Quaternion.Inverse(cHand.rotation) * (fist - cHand.position);
        Quaternion localRot = Quaternion.Inverse(cHand.rotation) * gunRot;
        EditorSceneManager.ClosePreviewScene(preview);

        var gun = (GameObject)PrefabUtility.InstantiatePrefab(blasterPrefab, socket);
        gun.transform.localPosition = localPos;
        gun.transform.localRotation = localRot;
        gun.transform.localScale = Vector3.one * BlasterScale; // Jammo's big cartoon fists hide a real-size pistol
        var muzzle = gun.transform.Find("Muzzle");
        var lightGo = new GameObject("MuzzleLight");
        lightGo.transform.SetParent(muzzle, false);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.45f, 0.85f, 1f);
        light.intensity = 2.2f;
        light.range = 3.5f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        var energy = new List<Renderer>();
        foreach (var r in gun.GetComponentsInChildren<MeshRenderer>(true))
            if (r.name.StartsWith("Coil") || r.name == "EnergyCell") energy.Add(r);
        gun.SetActive(false); // shown in Gun mode
        sb.AppendLine($"  Player/.../mixamorig:RightHand/GunSocket (scale 1/{handScale:F0}) > Blaster (prefab instance): local position {localPos} - in the right fist (between the wrist and the middle knuckle) in the pistol-idle pose, barrel along the character's forward, scale {BlasterScale} (about {0.36f * BlasterScale:F2} m long); " +
                      $"inactive until Gun mode; Muzzle at the barrel tip with MuzzleLight (point, cyan, 2.2, range 3.5, off except 0.05 s per shot); energy parts: {energy.Count}");
        return (gun, muzzle, light, energy.ToArray());
    }

    private static ImpactSettings Impact(Color color, float intensity, int sparks, Vector2 speed, Vector2 size, Vector2 life, float fwd, float up, int ring, float ringSpeed, float flash, float flashLife)
    {
        return new ImpactSettings
        {
            enabled = true, color = color, intensity = intensity, sparkCount = sparks, sparkSpeed = speed, sparkSize = size, sparkLifetime = life,
            forwardBias = fwd, upwardBias = up, ringCount = ring, ringSpeed = ringSpeed, flashSize = flash, flashLifetime = flashLife,
        };
    }

    private static void SetImpact(SerializedProperty p, ImpactSettings s)
    {
        p.FindPropertyRelative("enabled").boolValue = s.enabled;
        p.FindPropertyRelative("color").colorValue = s.color;
        p.FindPropertyRelative("intensity").floatValue = s.intensity;
        p.FindPropertyRelative("sparkCount").intValue = s.sparkCount;
        p.FindPropertyRelative("sparkSpeed").vector2Value = s.sparkSpeed;
        p.FindPropertyRelative("sparkSize").vector2Value = s.sparkSize;
        p.FindPropertyRelative("sparkLifetime").vector2Value = s.sparkLifetime;
        p.FindPropertyRelative("forwardBias").floatValue = s.forwardBias;
        p.FindPropertyRelative("upwardBias").floatValue = s.upwardBias;
        p.FindPropertyRelative("ringCount").intValue = s.ringCount;
        p.FindPropertyRelative("ringSpeed").floatValue = s.ringSpeed;
        p.FindPropertyRelative("flashSize").floatValue = s.flashSize;
        p.FindPropertyRelative("flashLifetime").floatValue = s.flashLifetime;
    }

    private static void Components(PlayerController player, Animator animator, GameObject gunModel, Transform muzzle, Light light, Renderer[] energy,
                                   LaserBolt bolt, PooledEffect impactSound, StringBuilder sb)
    {
        var go = player.gameObject;
        AudioSource sfx = null;
        var pa = go.GetComponent<PlayerAudio>();
        if (pa != null) sfx = new SerializedObject(pa).FindProperty("sfxSource").objectReferenceValue as AudioSource;
        var fx = go.GetComponent<PlayerAttackEffects>();
        var particleMat = fx != null ? new SerializedObject(fx).FindProperty("particleMaterial").objectReferenceValue as Material : null;

        var mode = go.GetComponent<PlayerWeaponMode>();
        if (mode == null) mode = go.AddComponent<PlayerWeaponMode>();
        var mso = new SerializedObject(mode);
        mso.FindProperty("gunModel").objectReferenceValue = gunModel;
        mso.FindProperty("cameraRig").objectReferenceValue = Object.FindAnyObjectByType<ThirdPersonCamera>();
        mso.FindProperty("audioSource").objectReferenceValue = sfx;
        mso.FindProperty("toGunClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "mode_switch_gun.wav");
        mso.FindProperty("toPunchClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "mode_switch_punch.wav");
        mso.ApplyModifiedPropertiesWithoutUndo();

        var gun = go.GetComponent<PlayerGun>();
        if (gun == null) gun = go.AddComponent<PlayerGun>();
        var gso = new SerializedObject(gun);
        gso.FindProperty("muzzle").objectReferenceValue = muzzle;
        gso.FindProperty("cameraRig").objectReferenceValue = Object.FindAnyObjectByType<ThirdPersonCamera>();
        gso.FindProperty("boltPrefab").objectReferenceValue = bolt;
        gso.FindProperty("impactSoundPrefab").objectReferenceValue = impactSound;
        gso.FindProperty("particleMaterial").objectReferenceValue = particleMat;
        gso.FindProperty("muzzleLight").objectReferenceValue = light;
        gso.FindProperty("audioSource").objectReferenceValue = sfx;
        gso.FindProperty("recoilBone").objectReferenceValue = FindBone(animator.transform, "mixamorig:RightForeArm");
        var en = gso.FindProperty("energyRenderers");
        en.arraySize = energy.Length;
        for (int i = 0; i < energy.Length; i++) en.GetArrayElementAtIndex(i).objectReferenceValue = energy[i];
        var spine = gso.FindProperty("spineBones");
        string[] bones = { "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2" };
        spine.arraySize = bones.Length;
        for (int i = 0; i < bones.Length; i++) spine.GetArrayElementAtIndex(i).objectReferenceValue = FindBone(animator.transform, bones[i]);
        // Punch-style bursts (values from the first combo hit, blue), smaller at the muzzle.
        SetImpact(gso.FindProperty("impact"), Impact(new Color(0.545f, 0.895f, 1f), 1f, 8, new Vector2(2f, 4f), new Vector2(0.03f, 0.06f), new Vector2(0.15f, 0.3f), 0.6f, 0f, 6, 3f, 0.45f, 0.07f));
        SetImpact(gso.FindProperty("muzzleBurst"), Impact(new Color(0.6f, 0.92f, 1f), 1f, 4, new Vector2(3f, 6f), new Vector2(0.02f, 0.04f), new Vector2(0.06f, 0.12f), 0.9f, 0f, 0, 0f, 0.28f, 0.05f));
        var cue = gso.FindProperty("fireSound");
        var clips = cue.FindPropertyRelative("clips");
        clips.arraySize = 2;
        clips.GetArrayElementAtIndex(0).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "laser_shot_01.wav");
        clips.GetArrayElementAtIndex(1).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(Sfx + "laser_shot_02.wav");
        cue.FindPropertyRelative("volume").floatValue = 0.5f;
        cue.FindPropertyRelative("pitch").vector2Value = new Vector2(0.95f, 1.06f);
        cue.FindPropertyRelative("cooldown").floatValue = 0.03f;
        gso.ApplyModifiedPropertiesWithoutUndo();

        var cam = Object.FindAnyObjectByType<ThirdPersonCamera>();
        var cso = new SerializedObject(cam);
        sb.AppendLine($"  Main Camera ThirdPersonCamera: aim view offset {cso.FindProperty("aimOffset").vector3Value} (right / up), aim distance {cso.FindProperty("aimDistance").floatValue} (normal {cso.FindProperty("distance").floatValue}), blended by PlayerWeaponMode");
        sb.AppendLine("  Player: PlayerWeaponMode (gunModel Blaster, layers GunLocomotion / GunUpperBody, blend 0.18 s, draw 0.14 s, camera aim view, switch sounds); " +
                      "PlayerGun (muzzle = Blaster/Muzzle, face camera 720 deg/s, spine aim max 70 deg, fire 0.16 s, bolt 70 m/s 1.6 s damage 12 knockback 2.5, pool 24/64, VFX_Particle bursts: impact = punch hit 1 style in blue (8 sparks, ring 6, flash 0.45), " +
                      "muzzle burst (4 sparks, flash 0.28), hit shake 0.04 m / 0.1 s, energy flare x2.5 for 0.12 s, impact sound pool 8, recoil 5 deg)");
    }

    // ============================================================================ HUD and touch

    private static void Hud(PlayerController player, StringBuilder sb)
    {
        var hud = GameObject.Find("HUD");
        foreach (var n in new[] { "CombatMode", "Crosshair" }) { var o = hud.transform.Find(n); if (o != null) Object.DestroyImmediate(o.gameObject); }
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(FontGuid));

        var panel = UI("CombatMode", hud.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(0f, -40f);
        panel.sizeDelta = new Vector2(280f, 72f);
        var back = UI("Backing", panel);
        Stretch(back);
        var bimg = back.gameObject.AddComponent<Image>();
        bimg.color = new Color(0.02f, 0.05f, 0.09f, 0.55f);
        bimg.raycastTarget = false;
        var accent = UI("Accent", panel);
        accent.anchorMin = new Vector2(0f, 0f); accent.anchorMax = new Vector2(1f, 0f); accent.pivot = new Vector2(0.5f, 0f);
        accent.sizeDelta = new Vector2(0f, 3f);
        var aimg = accent.gameObject.AddComponent<Image>();
        aimg.raycastTarget = false;
        var mode = Label("Mode", panel, font, "PUNCH", 34f, FontStyles.Bold);
        mode.characterSpacing = 6f;
        var mrt = mode.rectTransform;
        mrt.anchorMin = new Vector2(0f, 1f); mrt.anchorMax = new Vector2(1f, 1f); mrt.pivot = new Vector2(0.5f, 1f);
        mrt.anchoredPosition = new Vector2(0f, -4f); mrt.sizeDelta = new Vector2(0f, 42f);
        var hint = Label("Hint", panel, font, "RMB  switch", 20f, FontStyles.Normal);
        hint.color = new Color(0.75f, 0.82f, 0.9f);
        var hrt = hint.rectTransform;
        hrt.anchorMin = new Vector2(0f, 0f); hrt.anchorMax = new Vector2(1f, 0f); hrt.pivot = new Vector2(0.5f, 0f);
        hrt.anchoredPosition = new Vector2(0f, 6f); hrt.sizeDelta = new Vector2(0f, 24f);

        var cross = UI("Crosshair", hud.transform);
        cross.anchorMin = cross.anchorMax = cross.pivot = new Vector2(0.5f, 0.5f);
        cross.anchoredPosition = Vector2.zero;
        cross.sizeDelta = new Vector2(44f, 44f);
        var cg = cross.gameObject.AddComponent<CanvasGroup>();
        cg.alpha = 0f;
        cg.interactable = cg.blocksRaycasts = false;
        var parts = new List<Graphic>();
        var dot = UI("Dot", cross);
        dot.sizeDelta = new Vector2(5f, 5f);
        var dimg = dot.gameObject.AddComponent<Image>();
        dimg.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        parts.Add(dimg);
        foreach (var (pos, size) in new[] { (new Vector2(0f, 12f), new Vector2(2f, 9f)), (new Vector2(0f, -12f), new Vector2(2f, 9f)),
                                             (new Vector2(12f, 0f), new Vector2(9f, 2f)), (new Vector2(-12f, 0f), new Vector2(9f, 2f)) })
        {
            var tick = UI("Tick", cross);
            tick.anchoredPosition = pos;
            tick.sizeDelta = size;
            parts.Add(tick.gameObject.AddComponent<Image>());
        }
        foreach (var g in parts) g.raycastTarget = false;

        var display = panel.gameObject.AddComponent<CombatModeDisplay>();
        var so = new SerializedObject(display);
        so.FindProperty("weaponMode").objectReferenceValue = player.GetComponent<PlayerWeaponMode>();
        so.FindProperty("gun").objectReferenceValue = player.GetComponent<PlayerGun>();
        so.FindProperty("input").objectReferenceValue = Object.FindAnyObjectByType<PlayerInputHandler>();
        so.FindProperty("modeText").objectReferenceValue = mode;
        so.FindProperty("hintText").objectReferenceValue = hint;
        so.FindProperty("accent").objectReferenceValue = aimg;
        so.FindProperty("crosshair").objectReferenceValue = cg;
        var cp = so.FindProperty("crosshairParts");
        cp.arraySize = parts.Count;
        for (int i = 0; i < parts.Count; i++) cp.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("  HUD/CombatMode and HUD/Crosshair rebuilt (unchanged layout: top-centre label 280 x 72, centre crosshair 44 x 44)");
    }

    private static void TouchButton(StringBuilder sb)
    {
        var ui = Object.FindAnyObjectByType<MobileInputUI>(FindObjectsInactive.Include);
        var uso = new SerializedObject(ui);
        var attack = uso.FindProperty("attackButton").objectReferenceValue as MobileButton;
        var existing = attack.transform.parent.Find("WeaponButton");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);
        var go = Object.Instantiate(attack.gameObject, attack.transform.parent);
        go.name = "WeaponButton";
        var mb = go.GetComponent<MobileButton>();
        var bso = new SerializedObject(mb);
        bso.FindProperty("position").vector2Value = new Vector2(485f, 455f);
        bso.FindProperty("size").floatValue = 140f;
        bso.ApplyModifiedPropertiesWithoutUndo();
        var rt = (RectTransform)go.transform;
        rt.anchoredPosition = new Vector2(-485f, 455f);
        rt.sizeDelta = new Vector2(140f, 140f);
        var label = go.GetComponentInChildren<UnityEngine.UI.Text>(true);
        if (label != null) label.text = "MODE";
        uso.FindProperty("weaponButton").objectReferenceValue = mb;
        uso.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine("  MobileControls/SafeArea/WeaponButton rebuilt (unchanged: above Attack, 140 px, 'MODE')");
    }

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

    private static TextMeshProUGUI Label(string name, Transform parent, TMP_FontAsset font, string text, float size, FontStyles style)
    {
        var rt = UI(name, parent);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        return t;
    }
}
