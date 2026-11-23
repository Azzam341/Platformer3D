using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Builds the Turret and Flying Swooper enemies (ENEMY-002): importer settings, materials, VFX prefabs,
/// projectile prefab, Turret.prefab, Swooper.prefab, Swooper.controller, and places both in Demo.unity.
/// Idempotent: generated assets are overwritten in place and scene objects are never duplicated.
/// Run from Tools/Platformer3D/Build Enemy Prefabs, or in batch mode with
/// -executeMethod EnemyPrefabBuilder.BuildFromCommandLine.
/// </summary>
public static class EnemyPrefabBuilder
{
    // ---- Paths ----
    private const string TurretFbx = "Assets/Models/Turret/turret_single.fbx";
    private const string BatFbx = "Assets/Models/Swooper/Bat.fbx";
    private const string SwooperControllerPath = "Assets/Models/Swooper/Swooper.controller";
    private const string MaterialsDir = "Assets/Materials/Enemies";
    private const string VfxDir = "Assets/Prefabs/VFX";
    private const string ProjectileDir = "Assets/Prefabs/Projectiles";
    private const string PrefabsDir = "Assets/Prefabs";
    private const string SfxDir = "Assets/Audio/SFX/Enemies";
    private const string WalkerPrefab = "Assets/Prefabs/EnemyWalker.prefab";
    private const string VfxParticleMat = "Assets/VFX/VFX_Particle.mat";
    private const string VfxTrailMat = "Assets/VFX/VFX_Trail.mat";
    private const string DemoScene = "Assets/Scenes/Demo.unity";
    private const string LitShader = "Universal Render Pipeline/Lit";

    private const string ClipShot = SfxDir + "/turret_shot.ogg";
    private const string ClipCharge = SfxDir + "/turret_charge.ogg";
    private const string ClipImpact = SfxDir + "/projectile_impact.ogg";
    private const string ClipThud = SfxDir + "/swooper_land_thud.ogg";
    private const string ClipDeath = SfxDir + "/enemy_death_explosion.ogg";

    private static readonly List<string> Summary = new List<string>();

    // Fallback base colours (gamma) used only if the embedded FBX colour cannot be read.
    private static readonly Dictionary<string, Color> FallbackColors = new Dictionary<string, Color>
    {
        { "Turret_Dark", new Color(0.2745098f, 0.2980392f, 0.3411765f) },
        { "Turret_Metal", new Color(0.8431373f, 0.8705882f, 0.9098039f) },
        { "Turret_MetalDark", new Color(0.6750623f, 0.7100219f, 0.7735849f) },
        { "Turret_MetalRed", new Color(1f, 0.6285242f, 0.2028302f) },
        { "Bat_Main", new Color(0.35f, 0.28f, 0.4f) },
        { "Bat_Black", new Color(0.08f, 0.08f, 0.1f) },
        { "Bat_Belly", new Color(0.6f, 0.5f, 0.55f) },
        { "Bat_Nose", new Color(0.9f, 0.55f, 0.6f) },
        { "Bat_Eyes", new Color(1f, 0.9f, 0.2f) },
    };

    // ---- Entry points ----

    [MenuItem("Tools/Platformer3D/Build Enemy Prefabs")]
    public static void BuildFromMenu()
    {
        try { Run(); }
        catch (Exception e) { Debug.LogError("[EnemyPrefabBuilder] FAILED: " + e); }
    }

    public static void BuildFromCommandLine()
    {
        try
        {
            Run();
            Debug.Log("[EnemyPrefabBuilder] SUCCESS");
            EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogError("[EnemyPrefabBuilder] FAILED: " + e);
            EditorApplication.Exit(1);
        }
    }

    private static void Run()
    {
        Summary.Clear();
        EnsureFolder(MaterialsDir);
        EnsureFolder(VfxDir);
        EnsureFolder(ProjectileDir);

        ConfigureImporters();
        Dictionary<string, Material> mats = BuildMaterials();

        // Work in a throwaway scene so nothing leaks into Demo.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        GameObject impactVfx = BuildImpactVfx();
        GameObject muzzleFlash = BuildMuzzleFlash();
        GameObject dustVfx = BuildLandingDust();
        GameObject deathVfx = BuildDeathBurst();
        GameObject projectile = BuildProjectile(mats["Projectile_Glow"], impactVfx);
        GameObject turret = BuildTurret(projectile, muzzleFlash, deathVfx);
        GameObject swooper = BuildSwooper(dustVfx, deathVfx);

        AssetDatabase.SaveAssets();
        PlaceInDemo(turret, swooper);
        AssetDatabase.SaveAssets();
        Log("done: 4 VFX prefabs, TurretProjectile, Turret, Swooper, Swooper.controller, scene placement");
    }

    private static void Log(string message)
    {
        Summary.Add(message);
        Debug.Log("[EnemyPrefabBuilder] " + message);
    }

    // ---- 1. Importers ----

    private static void ConfigureImporters()
    {
        var turret = (ModelImporter)AssetImporter.GetAtPath(TurretFbx);
        if (turret == null) throw new Exception("Missing " + TurretFbx);
        turret.importAnimation = false;
        turret.animationType = ModelImporterAnimationType.None;
        turret.SaveAndReimport();

        var bat = (ModelImporter)AssetImporter.GetAtPath(BatFbx);
        if (bat == null) throw new Exception("Missing " + BatFbx);
        bat.importAnimation = true;
        bat.animationType = ModelImporterAnimationType.Generic;
        bat.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        bat.SaveAndReimport();

        bat = (ModelImporter)AssetImporter.GetAtPath(BatFbx);
        ModelImporterClipAnimation[] clips = bat.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
        {
            bool loop = clip.takeName.EndsWith("Bat_Flying") || clip.name.EndsWith("Bat_Flying");
            clip.loopTime = loop;
            clip.loopPose = loop;
            // In place: bake root motion into the pose from the original orientation/height.
            clip.lockRootRotation = true;
            clip.lockRootHeightY = true;
            clip.lockRootPositionXZ = true;
            clip.keepOriginalOrientation = true;
            clip.keepOriginalPositionY = true;
            clip.keepOriginalPositionXZ = true;
        }
        bat.clipAnimations = clips;
        bat.SaveAndReimport();
        Log("Bat clips: " + string.Join(", ", clips.Select(c => c.name + (c.loopTime ? "(loop)" : ""))));

        foreach (string path in new[] { ClipShot, ClipCharge, ClipImpact, ClipThud, ClipDeath })
        {
            var audio = AssetImporter.GetAtPath(path) as AudioImporter;
            if (audio == null) throw new Exception("Missing audio " + path);
            AudioImporterSampleSettings settings = audio.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            audio.defaultSampleSettings = settings;
            audio.forceToMono = true;
            audio.SaveAndReimport();
        }
    }

    // ---- 2. Materials ----

    private static Dictionary<string, Material> BuildMaterials()
    {
        var result = new Dictionary<string, Material>();
        RemapFbxMaterials(TurretFbx, "Turret_", new[] { "dark", "metal", "metalDark", "metalRed" }, result);
        RemapFbxMaterials(BatFbx, "Bat_", new[] { "Main", "Black", "Belly", "Nose", "Eyes" }, result);

        string glowPath = MaterialsDir + "/Projectile_Glow.mat";
        Material glow = LoadOrCreateMaterial(glowPath, out _);
        glow.SetColor("_BaseColor", new Color(1f, 0.35f, 0.05f, 1f));
        glow.EnableKeyword("_EMISSION");
        Color hdr = new Color(1f, 0.35f, 0.05f) * 4f;
        hdr.a = 1f;
        glow.SetColor("_EmissionColor", hdr);
        glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(glow);
        result["Projectile_Glow"] = glow;
        Log("materials: " + string.Join(", ", result.Keys));
        return result;
    }

    private static void RemapFbxMaterials(string fbxPath, string prefix, string[] expectedNames, Dictionary<string, Material> result)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(fbxPath);
        var embedded = AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>().ToList();

        var names = embedded.Select(m => m.name).Distinct().ToList();
        if (names.Count == 0) // already remapped on an earlier run: use the remap names, else the expected list
        {
            names = importer.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name).ToList();
            if (names.Count == 0) names = expectedNames.ToList();
        }
        Log(fbxPath + " materials: " + string.Join(", ", names));

        foreach (string sourceName in names)
        {
            string newName = prefix + char.ToUpperInvariant(sourceName[0]) + sourceName.Substring(1);
            string path = MaterialsDir + "/" + newName + ".mat";
            Material mat = LoadOrCreateMaterial(path, out bool created);
            if (created)
            {
                Color color;
                Material src = embedded.FirstOrDefault(m => m.name == sourceName);
                if (src != null && TryReadColor(src, out color)) { }
                else
                {
                    color = FallbackColors.TryGetValue(newName, out Color fb) ? fb : new Color(0.6f, 0.6f, 0.6f);
                    Log("fallback colour used for " + newName);
                }
                mat.SetColor("_BaseColor", color);
                mat.SetFloat("_Smoothness", 0.25f);
            }
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), sourceName), mat);
            result[newName] = mat;
        }
        importer.SaveAndReimport();
    }

    private static bool TryReadColor(Material m, out Color color)
    {
        color = Color.white;
        if (m.HasProperty("_BaseColor")) color = m.GetColor("_BaseColor");
        else if (m.HasProperty("_Color")) color = m.GetColor("_Color");
        else return false;
        color.a = 1f;
        return true;
    }

    private static Material LoadOrCreateMaterial(string path, out bool created)
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        created = mat == null;
        if (created)
        {
            Shader shader = Shader.Find(LitShader);
            if (shader == null) throw new Exception("Shader not found: " + LitShader);
            mat = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(mat, path);
        }
        return mat;
    }

    // ---- 3. VFX prefabs ----

    private static GameObject NewParticle(string name, out ParticleSystem ps)
    {
        var go = new GameObject(name);
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // settings can't change while playing
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(VfxParticleMat);
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.stopAction = ParticleSystemStopAction.None;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        return go;
    }

    private static Gradient FadeOut(Color color)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    private static void SetBurst(ParticleSystem ps, int count)
    {
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
    }

    private static void AddAudio(GameObject go, string clipPath, bool playOnAwake)
    {
        AudioSource a = go.AddComponent<AudioSource>();
        Configure3DAudio(a, playOnAwake);
        a.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
    }

    private static void Configure3DAudio(AudioSource a, bool playOnAwake)
    {
        a.playOnAwake = playOnAwake;
        a.loop = false;
        a.spatialBlend = 1f;
        a.minDistance = 2f;
        a.maxDistance = 30f;
        a.rolloffMode = AudioRolloffMode.Linear;
    }

    private static GameObject SavePrefab(GameObject go, string path)
    {
        GameObject asset = PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        if (asset == null) throw new Exception("Could not save " + path);
        return asset;
    }

    private static GameObject BuildMuzzleFlash()
    {
        GameObject go = NewParticle("Enemy_MuzzleFlash", out ParticleSystem ps);
        ParticleSystem.MainModule main = ps.main;
        main.duration = 0.15f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.14f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.5f, 0.1f));
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        SetBurst(ps, 8);
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone; // emits along +Z
        shape.angle = 18f;
        shape.radius = 0.03f;
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = FadeOut(Color.white);
        return SavePrefab(go, VfxDir + "/Enemy_MuzzleFlash.prefab");
    }

    private static GameObject BuildImpactVfx()
    {
        GameObject go = NewParticle("Enemy_ProjectileImpact", out ParticleSystem ps);
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = true;
        main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.25f, 0.05f));
        main.gravityModifier = 0.5f;
        main.stopAction = ParticleSystemStopAction.Destroy;
        SetBurst(ps, 12);
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.1f;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = FadeOut(Color.white);
        AddAudio(go, ClipImpact, true);
        return SavePrefab(go, VfxDir + "/Enemy_ProjectileImpact.prefab");
    }

    private static GameObject BuildLandingDust()
    {
        GameObject go = NewParticle("Enemy_LandingDust", out ParticleSystem ps);
        ParticleSystem.MainModule main = ps.main;
        main.duration = 0.6f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.65f, 0.63f, 0.6f, 0.8f), new Color(0.5f, 0.48f, 0.45f, 0.8f));
        SetBurst(ps, 14);
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle; // radial burst; rotated to lie flat on the ground
        shape.radius = 0.3f;
        shape.rotation = new Vector3(90f, 0f, 0f);
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = FadeOut(Color.white);
        return SavePrefab(go, VfxDir + "/Enemy_LandingDust.prefab");
    }

    private static GameObject BuildDeathBurst()
    {
        GameObject go = NewParticle("Enemy_DeathBurst", out ParticleSystem ps);
        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = true;
        main.duration = 0.9f; // longer than the explosion clip so Destroy never cuts the sound
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.65f, 0.15f), new Color(1f, 0.25f, 0.05f));
        main.gravityModifier = 0.6f;
        main.stopAction = ParticleSystemStopAction.Destroy;
        SetBurst(ps, 28);
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.25f;
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = FadeOut(Color.white);
        AddAudio(go, ClipDeath, true);
        return SavePrefab(go, VfxDir + "/Enemy_DeathBurst.prefab");
    }

    // ---- 4. Projectile ----

    private static GameObject BuildProjectile(Material glow, GameObject impactVfx)
    {
        var root = new GameObject("TurretProjectile");
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "Visual";
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = Vector3.one * 0.25f;
        var renderer = visual.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = glow;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        var trail = root.AddComponent<TrailRenderer>();
        trail.time = 0.15f;
        trail.startWidth = 0.2f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(VfxTrailMat);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.55f, 0.1f), 0f), new GradientColorKey(new Color(1f, 0.25f, 0.05f), 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = gradient;

        var damage = root.AddComponent<DamageSource>();
        Edit(damage, ("mode", (int)DamageSource.Mode.EventOnly), ("targetTag", "Player"));
        var projectile = root.AddComponent<EnemyProjectile>();
        Edit(projectile, ("impactVfx", impactVfx));
        return SavePrefab(root, ProjectileDir + "/TurretProjectile.prefab");
    }

    // ---- 5. Turret ----

    private static GameObject BuildTurret(GameObject projectilePrefab, GameObject muzzleFlashPrefab, GameObject deathVfxPrefab)
    {
        var root = new GameObject("Turret") { tag = "Enemy" };
        GameObject model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TurretFbx));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        // turret_single.fbx bakes a (2, 0, -1.5) m kit-grid offset into its root node; centre the turret on the prefab root
        // so colliders, hurtbox, health bar and detection range (all root-relative) line up with the mesh.
        model.transform.localPosition = Vector3.zero;

        Bounds raw = RenderersBounds(model);
        float scale = raw.size.y > 1e-4f ? 1.6f / raw.size.y : 1f;
        model.transform.localScale = Vector3.one * scale;
        Log($"Turret model raw height {raw.size.y:F3} m, scale {scale:F3}");

        Transform head = FindDeep(model.transform, "turret");
        if (head == null) throw new Exception("Turret head node 'turret' not found. Children: " + DescribeChildren(model.transform));
        Renderer[] barrelRenderers = head.GetComponentsInChildren<Renderer>(true).Where(r => r.transform != head).ToArray();
        if (barrelRenderers.Length == 0) throw new Exception("Turret barrels (children of 'turret') not found.");

        // Yaw/pitch pivots at the head pivot; the head goes under the pitch pivot.
        Transform yaw = new GameObject("YawPivot").transform;
        yaw.SetParent(model.transform, false);
        yaw.position = head.position;
        yaw.rotation = model.transform.rotation;
        Transform pitch = new GameObject("PitchPivot").transform;
        pitch.SetParent(yaw, false);
        head.SetParent(pitch, true);

        // Which way do the barrels point? Centre of the barrel bounds in YawPivot space.
        Vector3 barrelCentre = yaw.InverseTransformPoint(UnionBounds(barrelRenderers).center);
        bool barrelsPointMinusZ = barrelCentre.z < 0f;
        if (barrelsPointMinusZ) head.localRotation = Quaternion.Euler(0f, 180f, 0f) * head.localRotation;
        Log($"Turret barrels centre in YawPivot space {barrelCentre}; barrels point {(barrelsPointMinusZ ? "-Z: head rotated 180 deg about Y" : "+Z: no rotation")}");

        // Muzzle: barrel-tip centre (max Z in YawPivot space), nudged 0.1 m forward.
        Bounds barrelBounds = UnionBounds(barrelRenderers);
        float maxZ = float.MinValue;
        foreach (Vector3 corner in Corners(barrelBounds)) maxZ = Mathf.Max(maxZ, yaw.InverseTransformPoint(corner).z);
        Vector3 centreLocal = yaw.InverseTransformPoint(barrelBounds.center);
        Vector3 muzzleWorld = yaw.TransformPoint(new Vector3(centreLocal.x, centreLocal.y, maxZ)) + yaw.forward * 0.1f;
        Transform muzzle = new GameObject("Muzzle").transform;
        muzzle.SetParent(pitch, false);
        muzzle.position = muzzleWorld;
        muzzle.rotation = yaw.rotation;
        Log($"Turret muzzle at YawPivot-local {yaw.InverseTransformPoint(muzzleWorld)}");

        // Status light above and slightly behind the head.
        var lightGo = new GameObject("StatusLight");
        lightGo.transform.SetParent(pitch, false);
        float headTop = Corners(UnionBounds(head.GetComponentsInChildren<Renderer>(true))).Max(c => c.y);
        lightGo.transform.position = new Vector3(yaw.position.x, headTop + 0.1f, yaw.position.z) - yaw.forward * 0.15f;
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.range = 3f;
        light.intensity = 2.5f;
        light.color = new Color(0.2f, 1f, 0.3f);
        light.shadows = LightShadows.None;

        // Colliders from the final model bounds.
        Bounds bounds = RenderersBounds(model);
        float radius = Mathf.Max(bounds.extents.x, bounds.extents.z);
        float height = bounds.size.y;
        Vector3 centre = new Vector3(0f, bounds.center.y, 0f);
        var solid = root.AddComponent<CapsuleCollider>();
        solid.radius = radius;
        solid.height = height;
        solid.center = centre;
        MakeHurtbox(root.transform, centre, radius * 1.1f, height * 1.1f);

        // Components.
        var health = root.AddComponent<EnemyHealth>();
        Edit(health, ("maxHealth", 80f), ("currentHealth", 80f), ("iFrameDuration", 0.25f));
        var source = root.AddComponent<AudioSource>();
        Configure3DAudio(source, false);
        var sfx = root.AddComponent<EnemySfx>();
        Edit(sfx, ("source", source));

        Renderer[] modelRenderers = TintRenderers(model.transform);
        var flash = root.AddComponent<EnemyHitFlash>();
        Edit(flash, ("health", health));
        SetObjectArray(flash, "renderers", modelRenderers);

        var telegraph = root.AddComponent<EnemyTelegraph>();
        Edit(telegraph, ("pulseLight", light), ("warningClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ClipCharge)), ("sfx", sfx));
        SetObjectArray(telegraph, "renderers", modelRenderers);

        var weapon = root.AddComponent<TurretWeapon>();
        Edit(weapon, ("projectilePrefab", projectilePrefab.GetComponent<EnemyProjectile>()), ("muzzle", muzzle));

        var controller = root.AddComponent<TurretController>();
        Edit(controller, ("yawPivot", yaw), ("pitchPivot", pitch), ("weapon", weapon));

        var flashInstance = (GameObject)PrefabUtility.InstantiatePrefab(muzzleFlashPrefab);
        flashInstance.transform.SetParent(muzzle, false);
        var presentation = root.AddComponent<TurretPresentation>();
        Edit(presentation,
            ("controller", controller), ("weapon", weapon), ("telegraph", telegraph), ("sfx", sfx),
            ("statusLight", light), ("barrel", head),
            ("muzzleFlash", flashInstance.GetComponent<ParticleSystem>()),
            ("shotClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ClipShot)));

        var death = root.AddComponent<EnemyDeathSequence>();
        Edit(death, ("health", health), ("deathVfx", deathVfxPrefab), ("vfxAnchor", yaw));

        AddHealthBar(root.transform, health, 2.0f);
        return SavePrefab(root, PrefabsDir + "/Turret.prefab");
    }

    // ---- 6. Swooper ----

    private static GameObject BuildSwooper(GameObject dustPrefab, GameObject deathVfxPrefab)
    {
        var root = new GameObject("Swooper") { tag = "Enemy" };
        var cc = root.AddComponent<CharacterController>();
        cc.radius = 0.4f;
        cc.height = 0.8f;
        cc.center = new Vector3(0f, 0.4f, 0f);

        GameObject model = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BatFbx));
        model.name = "Model";
        model.transform.SetParent(root.transform, false);

        // Scale: largest horizontal extent (wingspan) about 1.6 m.
        Bounds raw = RenderersBounds(model);
        float widest = Mathf.Max(raw.size.x, raw.size.z);
        float scale = widest > 1e-4f ? 1.6f / widest : 1f;
        model.transform.localScale = Vector3.one * scale;
        Log($"Bat raw bounds size {raw.size}, scale {scale:F3}");

        // Forward: rotate so the Head bone points +Z relative to the body.
        Transform head = FindDeep(model.transform, "Head");
        Transform body = FindDeep(model.transform, "Body");
        float yaw = 0f;
        if (head != null)
        {
            Vector3 reference = body != null ? body.position : model.transform.position;
            Vector3 offset = head.position - reference;
            offset.y = 0f;
            if (offset.magnitude > 0.02f)
            {
                float exact = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
                yaw = -Mathf.Round(exact / 90f) * 90f; // rotate the head direction onto +Z (snapped: model axes are axis aligned)
                Log($"Bat forward: Head offset from {(body != null ? "Body bone" : "model root")} = ({offset.x:F3}, {offset.z:F3}), heading {exact:F1} deg, applied Model yaw {yaw:F0}");
            }
            else Log("Bat forward: Head offset too small to decide; Model yaw left at 0 (check in Editor)");
        }
        else Log("Bat forward: no 'Head' bone found; Model yaw left at 0 (check in Editor)");
        model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        // Body centre at about y 0.4, centred horizontally.
        Bounds fitted = RenderersBounds(model);
        model.transform.localPosition += new Vector3(-fitted.center.x, 0.4f - fitted.center.y, -fitted.center.z);
        Log($"Bat fitted bounds size {fitted.size}");

        // Animator controller.
        var animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = BuildSwooperController();
        animator.applyRootMotion = false;

        // Hitbox.
        var hitbox = new GameObject("Hitbox");
        hitbox.transform.SetParent(root.transform, false);
        hitbox.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        var sphere = hitbox.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = 0.7f;
        sphere.enabled = false; // the controller enables it only while swooping
        var hitboxBody = hitbox.AddComponent<Rigidbody>();
        hitboxBody.isKinematic = true;
        hitboxBody.useGravity = false;
        var hitboxDamage = hitbox.AddComponent<DamageSource>();
        Edit(hitboxDamage, ("mode", (int)DamageSource.Mode.Contact), ("contactInterval", 1f), ("targetTag", "Player"),
             ("damage", 15f), ("knockback", 9f));

        MakeHurtbox(root.transform, new Vector3(0f, 0.45f, 0f), 0.6f, 1.2f);

        var health = root.AddComponent<EnemyHealth>();
        Edit(health, ("maxHealth", 45f), ("currentHealth", 45f), ("iFrameDuration", 0.25f));
        var source = root.AddComponent<AudioSource>();
        Configure3DAudio(source, false);
        var sfx = root.AddComponent<EnemySfx>();
        Edit(sfx, ("source", source));

        Renderer[] modelRenderers = TintRenderers(model.transform);
        var flash = root.AddComponent<EnemyHitFlash>();
        Edit(flash, ("health", health));
        SetObjectArray(flash, "renderers", modelRenderers);
        var telegraph = root.AddComponent<EnemyTelegraph>();
        Edit(telegraph, ("sfx", sfx));
        SetObjectArray(telegraph, "renderers", modelRenderers);

        var controller = root.AddComponent<SwooperController>();
        Edit(controller, ("hitboxCollider", sphere), ("hitboxDamage", hitboxDamage), ("knockback.upwardSpeed", 1.5f));

        var dust = (GameObject)PrefabUtility.InstantiatePrefab(dustPrefab);
        dust.name = "LandingDust";
        dust.transform.SetParent(root.transform, false);
        dust.transform.localPosition = new Vector3(0f, 0.05f, 0f);

        var trailGo = new GameObject("SwoopTrail");
        trailGo.transform.SetParent(root.transform, false);
        trailGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
        var trail = trailGo.AddComponent<TrailRenderer>();
        trail.time = 0.25f;
        trail.startWidth = 0.4f;
        trail.endWidth = 0f;
        trail.minVertexDistance = 0.05f;
        trail.emitting = false;
        trail.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(VfxTrailMat);
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var trailGradient = new Gradient();
        trailGradient.SetKeys(new[] { new GradientColorKey(new Color(0.85f, 0.8f, 0.95f), 0f), new GradientColorKey(new Color(0.6f, 0.5f, 0.8f), 1f) },
                              new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = trailGradient;

        var presentation = root.AddComponent<SwooperPresentation>();
        Edit(presentation,
            ("controller", controller), ("animator", animator), ("telegraph", telegraph), ("sfx", sfx),
            ("body", model.transform), ("landingDust", dust.GetComponent<ParticleSystem>()),
            ("swoopTrail", trail), ("landClip", AssetDatabase.LoadAssetAtPath<AudioClip>(ClipThud)));
        // Wing transforms stay empty: the Animator drives the wings.

        var death = root.AddComponent<EnemyDeathSequence>();
        Edit(death, ("health", health), ("deathVfx", deathVfxPrefab), ("vfxAnchor", model.transform),
             ("groundCheck", cc), ("burstWhenGrounded", true));

        AddHealthBar(root.transform, health, 1.3f);
        return SavePrefab(root, PrefabsDir + "/Swooper.prefab");
    }

    private static AnimatorController BuildSwooperController()
    {
        AnimationClip Clip(string suffix)
        {
            AnimationClip found = AssetDatabase.LoadAllAssetsAtPath(BatFbx).OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__") && c.name.EndsWith(suffix));
            if (found == null) Log("WARNING: clip not found: " + suffix);
            return found;
        }

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SwooperControllerPath)
                         ?? AnimatorController.CreateAnimatorControllerAtPath(SwooperControllerPath);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        foreach (ChildAnimatorState child in machine.states.ToArray()) machine.RemoveState(child.state);

        AnimationClip flying = Clip("Bat_Flying");
        // Rest has no ground clip: placeholder is a slowed flying loop.
        (string name, AnimationClip clip, float speed)[] states =
        {
            ("Idle", flying, 0.7f), ("Hover", flying, 1f), ("Telegraph", Clip("Bat_Attack2"), 1f),
            ("Swoop", Clip("Bat_Attack"), 1f), ("Land", Clip("Bat_Hit"), 1f), ("Rest", flying, 0.3f),
            ("TakeOff", flying, 1.6f), ("Death", Clip("Bat_Death"), 1f),
        };
        foreach (var s in states)
        {
            AnimatorState state = machine.AddState(s.name);
            state.motion = s.clip;
            state.speed = s.speed;
            if (s.name == "Hover") machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Log("Swooper.controller states: " + string.Join(", ", states.Select(s => $"{s.name}={(s.clip != null ? s.clip.name : "NONE")}@{s.speed}")));
        return controller;
    }

    // ---- Shared prefab pieces ----

    private static void MakeHurtbox(Transform parent, Vector3 centre, float radius, float height)
    {
        var go = new GameObject("Hurtbox");
        go.transform.SetParent(parent, false);
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.isTrigger = true;
        capsule.center = centre;
        capsule.radius = radius;
        capsule.height = Mathf.Max(height, radius * 2f);
        var body = go.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        go.AddComponent<Hurtbox>();
    }

    private static void AddHealthBar(Transform parent, EnemyHealth health, float offsetY)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(WalkerPrefab);
        try
        {
            Transform source = FindDeep(contents.transform, "HealthBarCanvas");
            if (source == null) throw new Exception("HealthBarCanvas not found in " + WalkerPrefab);
            GameObject copy = Object.Instantiate(source.gameObject, parent, false);
            copy.name = "HealthBarCanvas";
            var bar = copy.GetComponentInChildren<HealthBar>(true);
            var billboard = copy.GetComponentInChildren<Billboard>(true);
            if (bar == null || billboard == null) throw new Exception("HealthBarCanvas copy is missing HealthBar/Billboard");
            Edit(bar, ("healthSource", health));
            Edit(billboard, ("worldOffset", new Vector3(0f, offsetY, 0f)));
            ((RectTransform)copy.transform).anchoredPosition = new Vector2(0f, offsetY);
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }

    // ---- 7. Scene placement ----

    private static void PlaceInDemo(GameObject turretPrefab, GameObject swooperPrefab)
    {
        Scene scene = EditorSceneManager.OpenScene(DemoScene, OpenSceneMode.Single);
        Physics.SyncTransforms();
        bool changed = false;
        changed |= PlaceOne(scene, turretPrefab, "Turret", 596f, 452f);
        changed |= PlaceOne(scene, swooperPrefab, "Swooper", 613f, 463f);
        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }

    private static bool PlaceOne(Scene scene, GameObject prefab, string name, float x, float z)
    {
        if (scene.GetRootGameObjects().Any(g => g.name == name))
        {
            Log($"scene: '{name}' already exists in Demo, left untouched");
            return false;
        }
        Vector3 position = default;
        bool free = false;
        for (int attempt = 0; attempt <= 5 && !free; attempt++)
        {
            float px = x + attempt * 2f;
            position = new Vector3(px, GroundHeight(px, z), z);
            Collider[] hits = Physics.OverlapSphere(position + Vector3.up * 1.2f, 1f, ~0, QueryTriggerInteraction.Ignore);
            free = hits.All(c => c is TerrainCollider);
            if (!free) Log($"scene: {name} spot {position} blocked by {hits.First(c => !(c is TerrainCollider)).name}, shifting +2 m in X");
        }
        if (!free) Log($"scene: WARNING {name} still overlapping after 5 shifts, placed at {position}");

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        instance.transform.SetPositionAndRotation(position, Quaternion.identity);
        Log($"scene: placed {name} at {position} facing +Z");
        return true;
    }

    private static float GroundHeight(float x, float z)
    {
        Terrain terrain = Terrain.activeTerrain != null ? Terrain.activeTerrain : Object.FindAnyObjectByType<Terrain>();
        if (terrain != null)
            return terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y;
        return Physics.Raycast(new Vector3(x, 1000f, z), Vector3.down, out RaycastHit hit, 2000f, ~0, QueryTriggerInteraction.Ignore)
            ? hit.point.y : 0f;
    }

    // ---- Helpers ----

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private static string DescribeChildren(Transform t) =>
        string.Join(", ", t.GetComponentsInChildren<Transform>(true).Select(c => c.name));

    private static Renderer[] TintRenderers(Transform root) => EnemyHitFlash.CollectTintRenderers(root);

    private static Bounds RenderersBounds(GameObject go) => UnionBounds(go.GetComponentsInChildren<Renderer>(true)
        .Where(r => !(r is ParticleSystemRenderer) && !(r is TrailRenderer)).ToArray());

    private static Bounds UnionBounds(Renderer[] renderers)
    {
        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return b;
    }

    private static IEnumerable<Vector3> Corners(Bounds b)
    {
        for (int i = 0; i < 8; i++)
            yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
    }

    /// <summary>Sets serialized properties by path. Supports objects, bool, int, enum index, float, string, Vector3.</summary>
    private static void Edit(Object target, params (string path, object value)[] sets)
    {
        var so = new SerializedObject(target);
        foreach ((string path, object value) in sets)
        {
            SerializedProperty p = so.FindProperty(path);
            if (p == null) throw new Exception($"Property '{path}' not found on {target.GetType().Name}");
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case Object o: p.objectReferenceValue = o; break;
                case bool b: p.boolValue = b; break;
                case int i when p.propertyType == SerializedPropertyType.Enum: p.enumValueIndex = i; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
                case string s: p.stringValue = s; break;
                case Vector3 v: p.vector3Value = v; break;
                default: throw new Exception($"Unsupported value type for '{path}': {value.GetType()}");
            }
        }
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetObjectArray(Object target, string path, Object[] values)
    {
        var so = new SerializedObject(target);
        SerializedProperty p = so.FindProperty(path);
        if (p == null) throw new Exception($"Property '{path}' not found on {target.GetType().Name}");
        p.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}
