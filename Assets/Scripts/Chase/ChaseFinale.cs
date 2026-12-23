using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The chase's ending (2026-12-23). About three minutes into a clean ride (<see cref="ravineAt"/>) a great ravine cuts
/// the road. The <see cref="ChaseDirector"/> keeps the last stretch clear and hands the run over here, <see cref="cutsceneLead"/>
/// metres before the edge; from then on nothing can be hit and everything is scripted, in six shots:
///   1. Front   — riding at the camera, the giant thundering right behind;
///   2. Ramp    — over the rider's shoulder, the ramp and the drop ahead;
///   3. Flight  — in profile, slow motion: the bike sails across, the giant leaps after it;
///   4. Landing — the bike touches down on the far side and shoots past the camera;
///   5. Fall    — the giant hits the cliff just short of the edge, drops and blows up at the bottom;
///   6. Slide   — the Akira slide: the bike swings side-on, leans right back and skids to a stop in front of the camera
///                with sparks, dust and red tail-light streaks, the ravine burning behind it.
/// Then the level is complete (<see cref="GameStateManager.CompleteLevel"/>) over that last picture.
///
/// All motion comes from <see cref="Step"/>, so the editor can preview the shots without entering Play Mode.
/// </summary>
[DefaultExecutionOrder(10)] // after BikeController and before the bike's visuals (50) and cameras (100)
public class ChaseFinale : MonoBehaviour
{
    public enum Shot { None, Front, Ramp, Flight, Landing, Fall, Slide, Done }

    [Header("Scene (found automatically if empty)")]
    [SerializeField] private BikeController bike;
    [SerializeField] private BikeVisual bikeVisual;
    [SerializeField] private RiderRig rider;
    [SerializeField] private BikeCamera bikeCamera;
    [SerializeField] private PursuerController pursuer;
    [SerializeField] private ChaseTrack track;
    [SerializeField] private GameStateManager game;
    [Tooltip("Canvases hidden during the cutscene (HUD, touch controls).")]
    [SerializeField] private Canvas[] hideCanvases = new Canvas[0];

    [Header("Set")]
    [Tooltip("Ramp with its origin at its foot, rising along +Z.")]
    [SerializeField] private GameObject rampPrefab;
    [SerializeField] private Material cliffMaterial;
    [Tooltip("Additive particles (fire, flashes).")]
    [SerializeField] private Material fireMaterial;
    [Tooltip("Alpha-blended smoke and dust.")]
    [SerializeField] private Material smokeMaterial;
    [Tooltip("Tyre marks on the road.")]
    [SerializeField] private Material skidMaterial;
    [Tooltip("Tail-light streaks (additive trail).")]
    [SerializeField] private Material trailMaterial;

    [Header("Where (absolute metres; keep the ravine on whole 2 m ground rows)")]
    [Tooltip("The ravine's near edge = the ramp's lip. 4900 m is 3:00 into a clean ride.")]
    [SerializeField] private float ravineAt = 4900f;
    [SerializeField, Range(20f, 80f)] private float ravineWidth = 46f;
    [SerializeField, Range(10f, 29f)] private float ravineDepth = 26f;
    [Tooltip("The cutscene starts this far before the edge.")]
    [SerializeField, Range(60f, 200f)] private float cutsceneLead = 110f;
    [Tooltip("No enemies or hazards from this far before the edge.")]
    [SerializeField, Range(80f, 400f)] private float clearRoad = 200f;

    [Header("Jump")]
    [SerializeField] private float rampLength = 16f;
    [SerializeField] private float rampHeight = 3f;
    [SerializeField, Range(20f, 50f)] private float jumpSpeed = 36f;
    [Tooltip("The bike lands this far past the far edge.")]
    [SerializeField, Range(2f, 20f)] private float landingPast = 7f;
    [SerializeField, Range(4f, 30f)] private float flightGravity = 14f;

    [Header("Timing")]
    [SerializeField, Range(0.3f, 3f)] private float frontShotTime = 1.5f;
    [SerializeField, Range(0.1f, 1f)] private float flightTimeScale = 0.38f;
    [SerializeField, Range(0.1f, 1f)] private float landingTimeScale = 0.55f;
    [SerializeField, Range(0.1f, 1f)] private float slideTimeScale = 0.6f;
    [Tooltip("The fall shot holds this long after the explosion.")]
    [SerializeField, Range(0f, 2f)] private float blastHold = 0.5f;
    [Tooltip("The last picture is held this long before the results screen.")]
    [SerializeField, Range(0f, 4f)] private float endHold = 1.4f;

    [Tooltip("Fade to black before the ending screen (s).")]
    [SerializeField, Range(0.1f, 4f)] private float fadeTime = 1.2f;

    [Header("Akira slide")]
    [SerializeField, Range(0.5f, 5f)] private float slideTime = 2.1f;
    [SerializeField, Range(10f, 60f)] private float slideDistance = 27f;
    [SerializeField, Range(0f, 60f)] private float slideLean = 47f;
    [SerializeField, Range(0f, 40f)] private float stopLean = 24f;

    [Header("Sound")]
    [SerializeField] private AudioClip roarClip;
    [SerializeField] private AudioClip wallHitClip;
    [SerializeField] private AudioClip blastClip;
    [SerializeField] private AudioClip skidClip;

    public Shot CurrentShot { get; private set; } = Shot.None;
    public bool Running => CurrentShot != Shot.None && CurrentShot != Shot.Done;
    public float StartAt => ravineAt - cutsceneLead;
    /// <summary>Encounter rows stop here (absolute metres).</summary>
    public float ClearFrom => ravineAt - clearRoad;
    /// <summary>The road must keep being built until the bike leaves the ground.</summary>
    public bool RoadStillNeeded => CurrentShot == Shot.None || CurrentShot == Shot.Front || CurrentShot == Shot.Ramp;
    /// <summary>The speed of time the current moment asks for (applied to Time.timeScale in play).</summary>
    public float WantedTimeScale { get; private set; } = 1f;

    private enum GiantState { Run, Leap, Drop, Gone }

    private Transform set;
    private ParticleSystem fire, smoke, dust;
    private TrailRenderer tailL, tailR, skidF, skidR;
    private Light blastLight;
    private AudioSource sound;
    private Camera cam;
    private RectTransform barTop, barBottom;
    private Image fade;
    private float bars;
    private float shotTime;
    private float bikeAbs, bikeX, speed;
    private float flightT, flightTotal, launchVy;
    private bool airborne, landed;
    private GiantState giant;
    private Animator giantAnim;
    private float giantAbs, giantY, giantX, giantVy, giantVz, giantPitch, gap;
    private float sinceBlast = -1f;
    private bool secondBlast;
    private float slideStart, sparkClock, stopClock;
    private float shakeAmp, shakeLeft, shakeTotal;
    private readonly ImpactSettings skidSparks = new ImpactSettings
    {
        color = new Color(1f, 0.62f, 0.22f), sparkCount = 7, sparkSpeed = new Vector2(3f, 10f), sparkSize = new Vector2(0.03f, 0.07f),
        sparkLifetime = new Vector2(0.2f, 0.5f), forwardBias = 0.55f, upwardBias = 1.5f, flashSize = 0.35f, flashLifetime = 0.06f
    };
    private readonly ImpactSettings wallSparks = new ImpactSettings
    {
        color = new Color(1f, 0.7f, 0.35f), sparkCount = 50, sparkSpeed = new Vector2(4f, 14f), sparkSize = new Vector2(0.05f, 0.12f),
        sparkLifetime = new Vector2(0.4f, 0.9f), forwardBias = 0.3f, upwardBias = 2f, flashSize = 3f, flashLifetime = 0.12f
    };

    /// <summary>
    /// Seconds of game time after which the landing and fall shots move on even without the giant (normally about 0.7 and
    /// 2 s): no input and no pause menu during the cutscene, so it must never wait forever.
    /// </summary>
    private const float ShotLimit = 5f;
    private float FarEdge => ravineAt + ravineWidth;
    private float LandAt => FarEdge + landingPast;

    // ================================================================ set-up

    /// <summary>
    /// Cuts the ravine and puts the ramp, cliffs and effects in place. Called by the director before the track is built.
    /// The set is a scene root, so the floating-origin shift carries it along.
    /// </summary>
    public void Prepare()
    {
        if (set != null) return;
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (bikeVisual == null && bike != null) bikeVisual = bike.GetComponent<BikeVisual>();
        if (rider == null && bike != null) rider = bike.GetComponentInChildren<RiderRig>(true);
        if (bikeCamera == null) bikeCamera = FindAnyObjectByType<BikeCamera>();
        if (pursuer == null) pursuer = FindAnyObjectByType<PursuerController>();
        if (track == null) track = FindAnyObjectByType<ChaseTrack>();
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
        cam = bikeCamera != null ? bikeCamera.GetComponent<Camera>() : Camera.main;

        track.SetRavine(ravineAt, FarEdge, ravineDepth);

        set = new GameObject("FinaleSet").transform;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(set.gameObject, gameObject.scene);
        set.position = new Vector3(0f, 0f, ChaseWorld.Local(ravineAt)); // origin = the near edge
        if (rampPrefab != null)
        {
            var ramp = Instantiate(rampPrefab, set);
            ramp.transform.localPosition = new Vector3(0f, 0f, -rampLength);
        }
        BuildCliff("CliffNear", 0f, 1f);
        BuildCliff("CliffFar", ravineWidth, -1f);
        BuildEnd("CliffLeft", -31f);
        BuildEnd("CliffRight", 31f);
        BuildFloor();

        fire = MakeParticles("Fire", fireMaterial, 300, 0f, 0.7f, 1.6f);
        smoke = MakeParticles("Smoke", smokeMaterial, 300, -0.02f, 0.5f, 2.2f);
        dust = MakeParticles("Dust", smokeMaterial, 300, -0.01f, 0.5f, 2.6f);
        var lightGo = new GameObject("BlastLight");
        lightGo.transform.SetParent(set, false);
        lightGo.transform.localPosition = new Vector3(0f, -ravineDepth * 0.5f, ravineWidth - 10f);
        blastLight = lightGo.AddComponent<Light>();
        blastLight.type = LightType.Point;
        blastLight.color = new Color(1f, 0.5f, 0.18f);
        blastLight.range = 70f;
        blastLight.intensity = 0f;
        blastLight.shadows = LightShadows.None;
        blastLight.enabled = false;

        var red = PlayerAttackEffects.FadeGradient(new Color(1f, 0.25f, 0.15f), new Color(1f, 0.04f, 0.02f));
        tailL = MakeTrail("TailLeft", trailMaterial, 0.55f, 0.13f, LineAlignment.View, red);
        tailR = MakeTrail("TailRight", trailMaterial, 0.55f, 0.13f, LineAlignment.View, red);
        var block = new MaterialPropertyBlock();
        foreach (var t in new[] { tailL, tailR })
        {
            t.GetPropertyBlock(block);
            block.SetColor("_Color", new Color(1.7f, 1.7f, 1.7f, 1f)); // glow of the shared additive trail shader
            t.SetPropertyBlock(block);
        }
        var rubber = new Gradient();
        rubber.SetKeys(new[] { new GradientColorKey(new Color(0.03f, 0.03f, 0.03f), 0f), new GradientColorKey(new Color(0.03f, 0.03f, 0.03f), 1f) },
                       new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.75f, 0.7f), new GradientAlphaKey(0f, 1f) });
        skidF = MakeTrail("SkidFront", skidMaterial, 60f, 0.2f, LineAlignment.TransformZ, rubber);
        skidR = MakeTrail("SkidRear", skidMaterial, 60f, 0.24f, LineAlignment.TransformZ, rubber);

        sound = set.gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.spatialBlend = 0f;
    }

    /// <summary>A rock wall that follows the rim's real height and hangs into the ravine (<paramref name="into"/> = +1 / -1 along z).</summary>
    private void BuildCliff(string label, float localZ, float into)
    {
        const float half = 40f, step = 2f;
        const int down = 13;
        int across = Mathf.RoundToInt(half * 2f / step) + 1;
        var verts = new Vector3[across * down];
        var uv = new Vector2[verts.Length];
        float rim = ravineAt + localZ;
        for (int j = 0; j < down; j++)
        {
            float f = j / (float)(down - 1);
            for (int i = 0; i < across; i++)
            {
                float x = -half + i * step;
                float top = track.RimHeight(x, rim);
                float y = Mathf.Lerp(top, -ravineDepth - 1f, f);
                // In front of the ground mesh's own slope (2 m over the full depth), bulging more further down.
                float bulge = 0.05f + 0.3f * Mathf.Clamp01(f * 4f) + 2f * f + 2.4f * Mathf.PerlinNoise(x * 0.17f + localZ + 11f, y * 0.21f + 40f) * Mathf.Clamp01(f * 4f);
                verts[j * across + i] = new Vector3(x, y, localZ + into * bulge);
                uv[j * across + i] = new Vector2(x / 7f, y / 7f);
            }
        }
        var tris = new int[(across - 1) * (down - 1) * 6];
        int n = 0;
        for (int j = 0; j < down - 1; j++)
            for (int i = 0; i < across - 1; i++)
            {
                int a = j * across + i, b = a + 1, c = a + across, d = c + 1;
                if (into > 0f) { tris[n++] = a; tris[n++] = c; tris[n++] = b; tris[n++] = b; tris[n++] = c; tris[n++] = d; }
                else { tris[n++] = a; tris[n++] = b; tris[n++] = c; tris[n++] = b; tris[n++] = d; tris[n++] = c; }
            }
        AddMesh(label, new Mesh { name = label, vertices = verts, uv = uv, triangles = tris });
    }

    /// <summary>Closes one end of the ravine (x = <paramref name="x"/>) with a rock wall up to the hill's height.</summary>
    private void BuildEnd(string label, float x)
    {
        const int down = 11;
        int along = Mathf.RoundToInt(ravineWidth / 2f) + 1;
        float into = -Mathf.Sign(x);
        var verts = new Vector3[along * down];
        var uv = new Vector2[verts.Length];
        for (int j = 0; j < down; j++)
            for (int i = 0; i < along; i++)
            {
                float z = ravineWidth * i / (along - 1);
                float y = Mathf.Lerp(track.RimHeight(x, ravineAt + z) + 1.5f, -ravineDepth - 1f, j / (float)(down - 1));
                float bulge = 3f * Mathf.PerlinNoise(z * 0.17f + 3f, y * 0.21f + 70f);
                verts[j * along + i] = new Vector3(x + into * bulge, y, z);
                uv[j * along + i] = new Vector2(z / 7f, y / 7f);
            }
        var tris = new int[(along - 1) * (down - 1) * 6];
        int n = 0;
        for (int j = 0; j < down - 1; j++)
            for (int i = 0; i < along - 1; i++)
            {
                int a = j * along + i, b = a + 1, c = a + along, d = c + 1;
                if (into < 0f) { tris[n++] = a; tris[n++] = c; tris[n++] = b; tris[n++] = b; tris[n++] = c; tris[n++] = d; }
                else { tris[n++] = a; tris[n++] = b; tris[n++] = c; tris[n++] = b; tris[n++] = d; tris[n++] = c; }
            }
        AddMesh(label, new Mesh { name = label, vertices = verts, uv = uv, triangles = tris });
    }

    /// <summary>Rock over the ground mesh's road and grass at the bottom.</summary>
    private void BuildFloor()
    {
        float y = -ravineDepth + 0.15f, w = 40f, l = ravineWidth;
        AddMesh("RavineFloor", new Mesh
        {
            name = "RavineFloor",
            vertices = new[] { new Vector3(-w, y, 0f), new Vector3(-w, y, l), new Vector3(w, y, l), new Vector3(w, y, 0f) },
            uv = new[] { new Vector2(-w / 7f, 0f), new Vector2(-w / 7f, l / 7f), new Vector2(w / 7f, l / 7f), new Vector2(w / 7f, 0f) },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        });
    }

    private void AddMesh(string label, Mesh mesh)
    {
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        var go = new GameObject(label);
        go.transform.SetParent(set, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = cliffMaterial;
    }

    private ParticleSystem MakeParticles(string label, Material material, int max, float gravity, float sizeFrom, float sizeTo)
    {
        var go = new GameObject(label);
        go.transform.SetParent(set, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.startSpeed = 0f;
        main.gravityModifier = gravity;
        var emission = ps.emission; emission.enabled = false;
        var shape = ps.shape; shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, sizeFrom, 1f, sizeTo));
        var drag = ps.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 100f;
        drag.drag = 1.1f;
        drag.multiplyDragByParticleSize = false;
        drag.multiplyDragByParticleVelocity = false;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = fade;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 3f;
        return ps;
    }

    private TrailRenderer MakeTrail(string label, Material material, float time, float width, LineAlignment alignment, Gradient color)
    {
        var go = new GameObject(label);
        go.transform.SetParent(set, false);
        if (alignment == LineAlignment.TransformZ) go.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward); // flat on the road
        var t = go.AddComponent<TrailRenderer>();
        t.emitting = false;
        t.time = time;
        t.widthMultiplier = width;
        t.minVertexDistance = 0.08f;
        t.alignment = alignment;
        t.textureMode = LineTextureMode.Stretch;
        t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        t.receiveShadows = false;
        t.sharedMaterial = material;
        t.colorGradient = color;
        return t;
    }

    // ================================================================ running

    /// <summary>Takes the run over. False if the game does not allow it now (dead, a menu open).</summary>
    public bool Begin()
    {
        if (set == null || CurrentShot != Shot.None || bike == null) return false;
        if (game != null && Application.isPlaying && !game.BeginCinematic()) return false;
        if (Application.isPlaying) HitStop.Cancel();
        bike.BeginCinematic();
        if (bikeCamera != null) bikeCamera.enabled = false;
        foreach (var c in hideCanvases) if (c != null) c.enabled = false;
        if (Application.isPlaying) BuildBars();

        bikeAbs = ChaseWorld.Absolute(bike.transform.position.z);
        bikeX = bike.transform.position.x;
        speed = bike.Speed;
        flightTotal = (LandAt - ravineAt) / jumpSpeed;
        launchVy = (0.5f * flightGravity * flightTotal * flightTotal - rampHeight) / flightTotal;

        if (pursuer != null)
        {
            giantAnim = pursuer.GetComponentInChildren<Animator>();
            // Close behind whatever happened before, or it would not reach the ravine in time for the fall shot.
            gap = Mathf.Clamp(Mathf.Abs(bike.transform.position.z - pursuer.transform.position.z), 5.5f, 12f);
            giantX = pursuer.transform.position.x;
            pursuer.enabled = false; // the finale moves the giant from here
        }
        giant = GiantState.Run;
        if (giantAnim != null) giantAnim.speed = 1.9f;
        PlaySound(roarClip, 0.9f);
        Cut(Shot.Front);
        return true;
    }

    private void Update()
    {
        if (!Running) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Step(dt);
        if (CurrentShot == Shot.Done) return;
        // Menus own the time scale; during the cutscene none can open.
        if (game == null || game.State == GameState.Playing) Time.timeScale = WantedTimeScale;
        bars = Mathf.MoveTowards(bars, 1f, Time.unscaledDeltaTime * 2.5f);
        SetBars(bars);
    }

    private void OnDisable()
    {
        if (Running && Application.isPlaying && (game == null || game.State == GameState.Playing)) Time.timeScale = 1f;
    }

    /// <summary>Advances the whole cutscene by <paramref name="dt"/> seconds of game time.</summary>
    public void Step(float dt)
    {
        shotTime += dt;
        StepGiant(dt);
        if (CurrentShot == Shot.Slide) StepSlide(dt);
        else StepRide(dt);
        StepBlast(dt);
        StepShots();
        if (Running) FrameCamera(dt);
    }

    private void Cut(Shot next)
    {
        CurrentShot = next;
        shotTime = 0f;
        WantedTimeScale = next == Shot.Flight ? flightTimeScale : next == Shot.Landing ? landingTimeScale : 1f;
        if (next == Shot.Slide) BeginSlide();
    }

    private void StepShots()
    {
        switch (CurrentShot)
        {
            case Shot.Front:
                if (shotTime >= frontShotTime) Cut(Shot.Ramp);
                break;
            case Shot.Ramp:
                if (airborne) Cut(Shot.Flight);
                break;
            case Shot.Flight:
                if (flightT >= flightTotal * 0.8f) Cut(Shot.Landing);
                break;
            case Shot.Landing:
                if (landed && (bikeAbs > LandAt + 13f || giant == GiantState.Drop) || shotTime >= ShotLimit) Cut(Shot.Fall);
                break;
            case Shot.Fall:
                if (sinceBlast < 0f && shotTime >= ShotLimit) ExplodeGiant();
                if (sinceBlast >= blastHold) Cut(Shot.Slide);
                break;
            case Shot.Slide:
                if (stopClock >= endHold) Finish();
                break;
        }
    }

    private void Finish()
    {
        CurrentShot = Shot.Done;
        if (!Application.isPlaying) return;
        Time.timeScale = 1f;
        StartCoroutine(FadeAndComplete());
    }

    /// <summary>Fades picture and scene sounds out, then shows the ending screen over black (it is a menu, above this fade).</summary>
    private System.Collections.IEnumerator FadeAndComplete()
    {
        var loops = new System.Collections.Generic.List<(AudioSource source, float volume)>();
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
            if (s.loop && s.isPlaying && s.gameObject.scene == gameObject.scene) loops.Add((s, s.volume)); // not the music: it handles menus itself
        for (float t = 0f; t < fadeTime; t += Time.unscaledDeltaTime)
        {
            float k = t / fadeTime;
            if (fade != null) fade.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, k));
            foreach (var (source, volume) in loops) if (source != null) source.volume = volume * (1f - k);
            yield return null;
        }
        if (fade != null) fade.color = Color.black;
        foreach (var (source, _) in loops) if (source != null) source.Stop();
        if (game != null) game.CompleteLevel();
    }

    // ---------------------------------------------------------------- the bike

    private float RampY(float abs) => abs > ravineAt ? 0f : Mathf.Clamp01((abs - (ravineAt - rampLength)) / rampLength) * rampHeight;
    private float RampAngle => Mathf.Atan2(rampHeight, rampLength) * Mathf.Rad2Deg;

    private void StepRide(float dt)
    {
        speed = Mathf.MoveTowards(speed, jumpSpeed, 10f * dt);
        if (airborne) speed = jumpSpeed;
        float vx = bikeX;
        bikeX = Mathf.Lerp(bikeX, 0f, 1f - Mathf.Exp(-dt * 3f));
        vx = (bikeX - vx) / dt;
        float y, vy = 0f, pitch = 0f, roll = -vx * 3f;
        if (airborne)
        {
            flightT += dt;
            bikeAbs = ravineAt + jumpSpeed * flightT;
            vy = launchVy - flightGravity * flightT;
            y = rampHeight + launchVy * flightT - 0.5f * flightGravity * flightT * flightT;
            float k = Mathf.Clamp01(flightT / flightTotal);
            // Nose follows the arc but comes up for a rear-wheel-first landing; a slow lean through the air.
            pitch = Mathf.Lerp(Mathf.Atan2(vy, jumpSpeed) * Mathf.Rad2Deg * 1.4f, 9f, Mathf.SmoothStep(0f, 1f, (k - 0.45f) / 0.5f));
            roll = 14f * Mathf.Sin(k * Mathf.PI);
            if (flightT >= flightTotal)
            {
                y = 0f;
                airborne = false;
                landed = true;
                bike.Jump.Drive(0f, vy, true);
                Shake(0.22f, 0.35f);
                Puffs(dust, 14, bikeAbs, 0.2f, 1.2f, new Color(0.84f, 0.78f, 0.68f, 0.75f), new Vector2(1f, 4f), new Vector2(0.6f, 1.4f), new Vector2(0.5f, 1.1f));
            }
        }
        else
        {
            bikeAbs += speed * dt;
            if (!landed && bikeAbs >= ravineAt)
            {
                bikeAbs = ravineAt;
                airborne = true;
                flightT = 0f;
                y = rampHeight;
                vy = launchVy;
                pitch = RampAngle;
            }
            else
            {
                y = landed ? 0f : RampY(bikeAbs);
                if (y > 0f) pitch = RampAngle * Mathf.Clamp01((bikeAbs - (ravineAt - rampLength)) / 2f);
            }
        }
        if (airborne) bike.Jump.Drive(y, vy, false);
        else bike.Jump.Drive(y, 0f, true);
        PlaceBike(y, speed, pitch, 0f, roll);
        bool streaks = airborne || landed;
        if (tailL.emitting != streaks) { tailL.Clear(); tailR.Clear(); tailL.emitting = tailR.emitting = streaks; }
    }

    private void PlaceBike(float y, float forwardSpeed, float noseUp, float yaw, float roll)
    {
        var p = new Vector3(bikeX, y, ChaseWorld.Local(bikeAbs));
        bike.SetCinematicMotion(p, forwardSpeed);
        if (bikeVisual != null) bikeVisual.CinematicPose = new Vector3(-noseUp, yaw, roll);
        var turn = Quaternion.Euler(-noseUp, yaw, roll);
        tailL.transform.position = p + turn * new Vector3(-0.12f, 0.78f, -0.95f);
        tailR.transform.position = p + turn * new Vector3(0.12f, 0.78f, -0.95f);
    }

    private void BeginSlide()
    {
        // The cut hides the ride from the landing to here.
        slideStart = LandAt + 9f;
        bikeAbs = slideStart;
        bikeX = 0f;
        landed = true;
        airborne = false;
        stopClock = 0f;
        if (bikeVisual != null) bikeVisual.WheelsLocked = true;
        sparkClock = 0f;
        PlaceBike(0f, jumpSpeed, 0f, 0f, 0f);
        tailL.Clear(); tailR.Clear();
        tailL.emitting = tailR.emitting = true;
        PlaySound(skidClip, 1f);
    }

    private void StepSlide(float dt)
    {
        const float power = 2.2f;
        float k = Mathf.Clamp01(shotTime / slideTime);
        bikeAbs = slideStart + slideDistance * (1f - Mathf.Pow(1f - k, power));
        float v = slideDistance * power / slideTime * Mathf.Pow(1f - k, power - 1f);

        float swing = Smooth(k, 0.06f, 0.4f);
        float yaw = 90f * swing + 7f * Smooth(k, 0.4f, 0.95f);
        // Turned to +90 the bike's right side faces back up the road, so a negative roll lies it back, wheels leading.
        float roll = -slideLean * Smooth(k, 0.08f, 0.36f) + (slideLean - stopLean) * Smooth(k, 0.68f, 1f);
        // A last rock on the suspension once it has stopped.
        if (k >= 1f) { stopClock += dt; roll += Mathf.Sin(stopClock * 11f) * 2.2f * Mathf.Exp(-stopClock * 5f); }
        bike.Jump.Drive(0f, 0f, true);
        PlaceBike(0f, v, 0f, yaw, roll);

        var heading = Quaternion.Euler(0f, yaw, 0f);
        Vector3 at = bike.transform.position;
        if (rider != null)
        {
            // The inside foot comes off the peg and skims the road.
            rider.RightFootDown = Smooth(k, 0.12f, 0.34f);
            rider.RightFootPoint = at + heading * new Vector3(0.74f, 0.09f, 0.3f);
        }
        Vector3 front = at + heading * new Vector3(0f, 0.03f, 0.78f), rear = at + heading * new Vector3(0f, 0.03f, -0.72f);
        skidF.transform.position = front;
        skidR.transform.position = rear;
        bool skidding = k > 0.07f && k < 1f;
        if (skidF.emitting != skidding) skidF.emitting = skidR.emitting = skidding;
        if (skidding && v > 1.5f)
        {
            sparkClock += dt;
            while (sparkClock >= 0.03f)
            {
                sparkClock -= 0.03f;
                float power01 = Mathf.Clamp01(v / 20f);
                if (ChaseEffects.Instance != null)
                {
                    ChaseEffects.Instance.Burst(skidSparks, rear, Vector3.forward);
                    if (power01 > 0.35f) ChaseEffects.Instance.Burst(skidSparks, front, Vector3.forward);
                }
                var tint = new Color(0.86f, 0.8f, 0.7f, 0.75f * power01 + 0.15f);
                EmitOne(dust, rear + Vector3.up * 0.15f, new Vector3(UnityEngine.Random.Range(-2f, 2f), UnityEngine.Random.Range(0.4f, 1.8f), v * 0.15f), UnityEngine.Random.Range(1.3f, 2.6f), UnityEngine.Random.Range(1f, 2f), tint);
                EmitOne(dust, front + Vector3.up * 0.15f, new Vector3(UnityEngine.Random.Range(-1f, 2.5f), UnityEngine.Random.Range(0.3f, 1.2f), v * 0.1f), UnityEngine.Random.Range(0.9f, 1.8f), UnityEngine.Random.Range(0.8f, 1.5f), tint);
            }
        }
        if (!secondBlast && k > 0.12f)
        {
            secondBlast = true; // the column that climbs out of the ravine behind the slide
            Blast(-5f, 1.5f);
        }
        if (k >= 1f && tailL.emitting) tailL.emitting = tailR.emitting = false;
        WantedTimeScale = k < 1f ? Mathf.Lerp(1f, slideTimeScale, Smooth(k, 0.12f, 0.35f)) : 1f;
    }

    private static float Smooth(float k, float from, float to) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, k));

    // ---------------------------------------------------------------- the giant

    private void StepGiant(float dt)
    {
        if (pursuer == null || giant == GiantState.Gone) return;
        giantX = Mathf.Lerp(giantX, -0.5f, 1f - Mathf.Exp(-dt * 2f));
        float wall = FarEdge - 3.2f;
        switch (giant)
        {
            case GiantState.Run:
                if (!airborne && !landed) { gap = Mathf.MoveTowards(gap, 9f, 1.6f * dt); giantAbs = bikeAbs + speed * dt - gap; }
                else giantAbs += jumpSpeed * dt;
                giantY = RampY(giantAbs);
                if (giantAbs >= ravineAt)
                {
                    // The leap: an arc that meets the far wall 5 m under its edge.
                    const float t = 1.7f;
                    giant = GiantState.Leap;
                    giantAbs = ravineAt;
                    giantY = rampHeight;
                    giantVz = (wall - ravineAt) / t;
                    giantVy = (-5f - rampHeight + 0.5f * flightGravity * t * t) / t;
                    if (giantAnim != null) { giantAnim.speed = 0.55f; giantAnim.CrossFadeInFixedTime("Punch", 0.12f); }
                    PlaySound(roarClip, 1f);
                }
                break;
            case GiantState.Leap:
                giantVy -= flightGravity * dt;
                giantY += giantVy * dt;
                giantAbs += giantVz * dt;
                giantPitch = Mathf.MoveTowards(giantPitch, 22f, 25f * dt);
                if (giantAbs >= wall)
                {
                    giant = GiantState.Drop;
                    giantAbs = wall;
                    giantVz = -4f;
                    giantVy = -2f;
                    if (giantAnim != null) { giantAnim.speed = 0.8f; giantAnim.CrossFadeInFixedTime("Death", 0.15f); }
                    PlaySound(wallHitClip, 1f);
                    Shake(0.3f, 0.45f);
                    var at = new Vector3(giantX, giantY + 2.2f, ChaseWorld.Local(FarEdge - 2.6f));
                    if (ChaseEffects.Instance != null) ChaseEffects.Instance.Burst(wallSparks, at, Vector3.back);
                    for (int i = 0; i < 16; i++)
                        EmitOne(dust, at + UnityEngine.Random.insideUnitSphere * 1.5f, UnityEngine.Random.insideUnitSphere * 4f, UnityEngine.Random.Range(1f, 2.4f), UnityEngine.Random.Range(0.8f, 1.6f), new Color(0.5f, 0.47f, 0.42f, 0.55f));
                }
                break;
            case GiantState.Drop:
                giantVy -= 20f * dt;
                giantY += giantVy * dt;
                giantAbs += giantVz * dt;
                giantPitch -= 75f * dt; // tips over backwards
                if (giantY <= -ravineDepth + 0.5f)
                {
                    ExplodeGiant();
                    return;
                }
                break;
        }
        pursuer.transform.SetPositionAndRotation(new Vector3(giantX, giantY, ChaseWorld.Local(giantAbs)), Quaternion.Euler(giantPitch, 0f, 0f));
    }

    private void ExplodeGiant()
    {
        giant = GiantState.Gone;
        if (pursuer != null) pursuer.gameObject.SetActive(false);
        sinceBlast = 0f;
        Blast(-ravineDepth + 1f, 1f);
        PlaySound(blastClip, 1f);
        Shake(0.5f, 0.9f);
    }

    private void StepBlast(float dt)
    {
        if (sinceBlast < 0f) return;
        sinceBlast += dt;
        float flicker = 0.8f + 0.2f * Mathf.PerlinNoise(sinceBlast * 14f, 0.5f);
        blastLight.enabled = true;
        blastLight.intensity = (40f + 260f * Mathf.Exp(-sinceBlast * 2.2f)) * flicker;
        // The wreck keeps burning: smoke and flames climb out of the ravine behind the slide.
        if (CurrentShot == Shot.Slide && UnityEngine.Random.value < dt * 34f)
        {
            Vector3 at = BlastPoint(-5f) + new Vector3(UnityEngine.Random.Range(-5f, 5f), 0f, UnityEngine.Random.Range(-4f, 4f));
            EmitOne(smoke, at, new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(14f, 24f), 0f), UnityEngine.Random.Range(5f, 9f), UnityEngine.Random.Range(2f, 3.2f), new Color(0.14f, 0.13f, 0.13f, 0.6f));
            EmitOne(fire, at, new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(10f, 18f), 0f), UnityEngine.Random.Range(4f, 7f), UnityEngine.Random.Range(0.5f, 1f), new Color(1f, 0.42f, 0.1f, 0.8f));
        }
    }

    private Vector3 BlastPoint(float y) => new Vector3(giantX, y, ChaseWorld.Local(FarEdge - 9f));

    private void Blast(float y, float scale)
    {
        Vector3 at = BlastPoint(y);
        for (int i = 0; i < 46; i++)
        {
            Vector3 d = UnityEngine.Random.insideUnitSphere;
            Color c = Color.Lerp(new Color(1f, 0.75f, 0.35f, 0.9f), new Color(1f, 0.28f, 0.06f, 0.9f), UnityEngine.Random.value);
            EmitOne(fire, at + d * 2f, new Vector3(d.x * 9f, 5f + Mathf.Abs(d.y) * 20f, d.z * 9f) * scale, UnityEngine.Random.Range(2.5f, 6f) * scale, UnityEngine.Random.Range(0.5f, 1.3f), c);
        }
        for (int i = 0; i < 26; i++)
        {
            Vector3 d = UnityEngine.Random.insideUnitSphere;
            EmitOne(smoke, at + d * 3f, new Vector3(d.x * 6f, 6f + Mathf.Abs(d.y) * 16f, d.z * 6f) * scale, UnityEngine.Random.Range(3f, 6.5f) * scale, UnityEngine.Random.Range(1.8f, 3.4f), new Color(0.13f, 0.12f, 0.12f, 0.7f));
        }
    }

    private void Puffs(ParticleSystem ps, int count, float abs, float y, float spread, Color color, Vector2 pushOut, Vector2 size, Vector2 life)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 c = UnityEngine.Random.insideUnitCircle;
            EmitOne(ps, new Vector3(bikeX + c.x * spread, y, ChaseWorld.Local(abs) + c.y * spread),
                    new Vector3(c.x, 0.35f, c.y) * UnityEngine.Random.Range(pushOut.x, pushOut.y),
                    UnityEngine.Random.Range(size.x, size.y), UnityEngine.Random.Range(life.x, life.y), color);
        }
    }

    private static void EmitOne(ParticleSystem ps, Vector3 position, Vector3 velocity, float size, float life, Color color)
    {
        if (ps == null) return;
        ps.Emit(new ParticleSystem.EmitParams
        {
            position = position, velocity = velocity, startSize = size, startLifetime = life, startColor = color,
            rotation = UnityEngine.Random.Range(0f, 360f)
        }, 1);
    }

    // ---------------------------------------------------------------- the camera

    private void FrameCamera(float dt)
    {
        if (cam == null) return;
        Vector3 b = bike.transform.position;
        Vector3 g = pursuer != null ? pursuer.transform.position : b;
        Vector3 pos, look;
        float fov, tilt = 0f;
        switch (CurrentShot)
        {
            case Shot.Front:
                pos = new Vector3(b.x + 2.3f, 1.15f, b.z + 6.4f - shotTime * 0.5f);
                look = new Vector3(b.x - 0.4f, 1.75f, b.z - 3f);
                fov = 46f;
                break;
            case Shot.Ramp:
                pos = new Vector3(b.x + 1.5f, b.y + 2.1f, b.z - 5f);
                look = new Vector3(b.x - 0.2f, b.y + 1.3f, b.z + 14f);
                fov = 62f;
                break;
            case Shot.Flight:
            {
                float mid = ChaseWorld.Local(ravineAt + ravineWidth * 0.5f);
                float k = Mathf.Clamp01(flightT / flightTotal);
                pos = new Vector3(15f, 4.4f, mid + Mathf.Lerp(-7f, 6f, k));
                look = Vector3.Lerp(b + Vector3.up * 0.6f, g + Vector3.up * 1.8f, 0.38f);
                fov = 43f;
                break;
            }
            case Shot.Landing:
                pos = new Vector3(-3.4f, 0.8f, ChaseWorld.Local(LandAt + 9f));
                look = b + Vector3.up * 0.9f;
                look.z = Mathf.Min(look.z, pos.z - 2.5f); // lets the bike shoot past instead of whipping round
                fov = 55f;
                break;
            case Shot.Fall:
                pos = new Vector3(7f, -2f, ChaseWorld.Local(FarEdge - 14f));
                look = giant == GiantState.Gone ? BlastPoint(-ravineDepth + 5f) : g + Vector3.up * 1.5f;
                fov = 56f;
                break;
            default: // Slide: low on the road, backing off ahead of the bike; off its nose, so the lean reads
            {
                float k = shotTime / slideTime, close = Smooth(k, 0f, 0.8f), push = Smooth(k, 0.8f, 1.8f);
                pos = b + new Vector3(Mathf.Lerp(0.6f, 2.5f, close), 0.42f + 0.1f * push, Mathf.Lerp(8.5f, 4.1f, close) - 0.35f * push);
                // Aimed past the bike towards the burning ravine: the bike sits right of centre, the fire left.
                look = b + new Vector3(Mathf.Lerp(0f, 0.75f, close), Mathf.Lerp(1.1f, 1.0f, close), 0f);
                fov = 44f;
                tilt = -7f * Smooth(k, 0.1f, 0.5f);
                break;
            }
        }
        if (shakeLeft > 0f)
        {
            shakeLeft -= dt;
            float a = shakeAmp * Mathf.Clamp01(shakeLeft / shakeTotal) * (bikeCamera != null ? bikeCamera.ShakeScale : 1f);
            float t = shakeLeft * 31f;
            pos += new Vector3(Mathf.PerlinNoise(t, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, t) - 0.5f, 0f) * (2f * a);
        }
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up) * Quaternion.Euler(0f, 0f, tilt));
        cam.fieldOfView = fov;
    }

    private void Shake(float amplitude, float duration)
    {
        shakeAmp = amplitude;
        shakeLeft = shakeTotal = Mathf.Max(0.01f, duration);
    }

    private void PlaySound(AudioClip clip, float volume)
    {
        if (clip != null && sound != null && Application.isPlaying) sound.PlayOneShot(clip, volume);
    }

    // ---------------------------------------------------------------- letterbox

    private void BuildBars()
    {
        var go = new GameObject("FinaleLetterbox", typeof(RectTransform));
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 150; // over the HUD and touch controls, under the menus (200)
        barTop = Bar(go.transform, "Top");
        barBottom = Bar(go.transform, "Bottom");
        var cover = Bar(go.transform, "Fade");
        cover.anchorMin = Vector2.zero; cover.anchorMax = Vector2.one;
        cover.offsetMin = cover.offsetMax = Vector2.zero;
        fade = cover.GetComponent<Image>();
        fade.color = Color.clear;
        SetBars(0f);
    }

    private static RectTransform Bar(Transform parent, string label)
    {
        var img = new GameObject(label, typeof(RectTransform)).AddComponent<Image>();
        img.color = Color.black;
        img.raycastTarget = false;
        img.rectTransform.SetParent(parent, false);
        return img.rectTransform;
    }

    private void SetBars(float amount)
    {
        if (barTop == null) return;
        float h = 0.105f * Mathf.SmoothStep(0f, 1f, amount);
        barTop.anchorMin = new Vector2(0f, 1f - h); barTop.anchorMax = Vector2.one;
        barBottom.anchorMin = Vector2.zero; barBottom.anchorMax = new Vector2(1f, h);
        barTop.offsetMin = barTop.offsetMax = barBottom.offsetMin = barBottom.offsetMax = Vector2.zero;
    }
}
