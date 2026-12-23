using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the motorcycle chase (Chapter 02):
///   1. Waits while the story comic plays (the level is in a cinematic: no input, the bike parked, the camera held on
///      a hero framing that matches the comic's last panel, the giant right behind).
///   2. Adjustment period (<see cref="introDuration"/>, about 2.5 s): the bike rolls off at a gentle speed, the camera
///      settles into the chase view, nothing is on the road.
///   3. Introduction (to about 750 m): an almost clear road that teaches one thing at a time: steer, jump, the danger
///      meter, boost, brake, wheelie, shoot (<see cref="ChaseTutorial"/> shows each prompt).
///   4. The chase itself is a fixed list of rows (<see cref="Plan"/>, 2026-12-24) in stages: Practice (each threat met
///      alone, then in pairs), Escalation (turrets, rocks, ravines, combinations) and the Final Chase, with short clear
///      stretches after the checkpoints. The lanes and sides stay random. Every row leaves a way through: a free lane,
///      a jump, or a walker the blaster can shoot. On three of the clear stretches the giant charges
///      (<see cref="SurgesAt"/>) with a full boost to answer it. Speed rises with distance.
///   5. The ending: about three minutes in (4900 m) the road is cleared and <see cref="ChaseFinale"/> takes over: the jump
///      over the great ravine, the giant's fall, the slide, and the level is complete. Without a finale it is endless.
/// Everything spawned is pooled and prewarmed behind the comic (no instantiation during the ride). The world is
/// shifted back every 2 km (<see cref="ChaseWorld"/>). Distance and best distance go to the HUD and are saved
/// (<see cref="GameProgress"/>); the blaster's heat and kills go to the HUD, and each kill pushes the giant back a little.
///
/// Checkpoints (2026-12-15): gates over the road at <see cref="checkpointsAt"/> (the starts of the logs, turrets and
/// mixed stages). Riding through one records it in <see cref="LevelSession.Checkpoint"/>; Game Over's Retry reloads the
/// scene and the run resumes there: the road is built from that distance, the lessons are skipped, the first stretch
/// is clear while the bike gets going, and the giant starts at its usual distance behind.
/// </summary>
[DefaultExecutionOrder(-10)]
public class ChaseDirector : MonoBehaviour, IChasePlanner
{
    public enum RowType
    {
        None, Walker, WalkerPair, LogFull, LogHalf, Rock, Bat, Gap, RockWalker,
        WalkerWall, WalkerColumn, WalkerSlalom, BatPair, LogWalker, Turret, TurretWalker
    }

    [Header("Scene (found automatically if empty)")]
    [SerializeField] private BikeController bike;
    [SerializeField] private BikeCamera bikeCamera;
    [SerializeField] private PursuerController pursuer;
    [SerializeField] private ChaseTrack track;
    [SerializeField] private ChaseTutorial tutorial;
    [SerializeField] private ChaseHUD hud;
    [SerializeField] private GameStateManager game;
    [SerializeField] private BikeBlaster blaster;
    [Tooltip("The ending. Empty = the chase never ends.")]
    [SerializeField] private ChaseFinale finale;

    [Header("Spawned things (pooled)")]
    [SerializeField] private GameObject walkerPrefab;
    [SerializeField] private GameObject batPrefab;
    [SerializeField] private GameObject logFullPrefab;
    [SerializeField] private GameObject logHalfPrefab;
    [SerializeField] private GameObject rockPrefab;
    [Tooltip("Warning marker placed on both road edges before a ravine (the levels' red hazard skull).")]
    [SerializeField] private GameObject gapMarkerPrefab;
    [Tooltip("Cannon turret placed beside the road (ChaseTurret).")]
    [SerializeField] private GameObject turretPrefab;
    [Tooltip("The turrets' shell (ChaseShell); the turrets borrow them from this director's pools.")]
    [SerializeField] private GameObject shellPrefab;
    [Tooltip("Gate over the road at each checkpoint (ChaseCheckpointGate).")]
    [SerializeField] private GameObject checkpointGatePrefab;

    [Header("Checkpoints (absolute metres, ascending)")]
    [Tooltip("Where Retry resumes after being caught. Defaults: the starts of the ravines, turrets, combinations and the final chase.")]
    [SerializeField] private float[] checkpointsAt = { 1100f, 1900f, 2800f, 3420f };
    [Tooltip("Road kept clear ahead of a resumed run while the bike gets up to speed (m).")]
    [SerializeField, Range(40f, 300f)] private float checkpointClearRoad = 100f;

    [Header("Hand-over from the story")]
    [SerializeField, Range(5f, 25f)] private float introSpeed = 17f;
    [Tooltip("Adjustment period: seconds of clear road while the camera settles behind the bike.")]
    [SerializeField, Range(1f, 5f)] private float introDuration = 2.6f;
    [Tooltip("Hero framing (position relative to the bike): front three-quarter, the giant behind.")]
    [SerializeField] private Vector3 heroCameraOffset = new Vector3(3.4f, 1.5f, 5.2f);
    [SerializeField] private Vector3 heroLookAt = new Vector3(0f, 1.5f, -3f);
    [Tooltip("Field of view of the hero framing (the comic's last panel is drawn with it); the settle widens it to the chase's.")]
    [SerializeField, Range(15f, 90f)] private float heroFieldOfView = 60f;
    [SerializeField, Range(2f, 20f)] private float pursuerStartDistance = 6f;

    [Header("Speed")]
    [SerializeField, Range(5f, 40f)] private float startSpeed = 20f;
    [SerializeField, Range(10f, 50f)] private float topSpeed = 34f;
    [Tooltip("Distance over which the speed rises from start to top (m).")]
    [SerializeField, Range(500f, 20000f)] private float topSpeedDistance = 4000f;

    [Header("The giant's charges")]
    [Tooltip("How close behind the bike a charge brings it (m), and how long it takes (s).")]
    [SerializeField, Range(3f, 8f)] private float surgeDistance = 4.5f;
    [SerializeField, Range(0.3f, 5f)] private float surgeTime = 1.5f;
    [Tooltip("The giant can't catch the rider before this point: the lessons (m).")]
    [SerializeField] private float forgivingUntil = 800f;

    /// <summary>One row of the chase: what stands where (absolute metres). A row must fit into its 30 m road segment.</summary>
    public readonly struct Row
    {
        public readonly float At;
        public readonly RowType Type;
        public Row(float at, RowType type) { At = at; Type = type; }
    }

    /// <summary>Clear stretches where the giant charges and the rider needs the boost (absolute metres).</summary>
    public static readonly float[] SurgesAt = { 1785f, 2850f, 4030f };

    /// <summary>The whole chase, start to ending.</summary>
    public static readonly Row[] Plan =
    {
        // Introduction: room for one lesson after the other (ChaseTutorial).
        new Row(135f, RowType.LogHalf), new Row(ChaseTutorial.JumpLogAt, RowType.LogFull), new Row(565f, RowType.LogHalf),
        new Row(ChaseTutorial.WallAt, RowType.WalkerWall),
        // Practice: single threats, then pairs; the first ravines and bats.
        new Row(800f, RowType.WalkerPair), new Row(845f, RowType.LogFull), new Row(905f, RowType.WalkerSlalom), new Row(975f, RowType.LogHalf),
        new Row(1035f, RowType.WalkerWall),
        new Row(1215f, RowType.Gap), new Row(1275f, RowType.WalkerPair), new Row(1325f, RowType.LogWalker), new Row(1395f, RowType.Bat),
        new Row(1450f, RowType.WalkerColumn), new Row(1515f, RowType.LogFull), new Row(1575f, RowType.Gap), new Row(1625f, RowType.BatPair),
        new Row(1695f, RowType.WalkerWall), new Row(1755f, RowType.LogWalker),
        // Escalation: turrets and rocks, combinations closer together.
        new Row(2010f, RowType.Turret), new Row(2070f, RowType.WalkerPair), new Row(2175f, RowType.Gap), new Row(2225f, RowType.RockWalker),
        new Row(2285f, RowType.TurretWalker), new Row(2345f, RowType.BatPair), new Row(2405f, RowType.WalkerSlalom), new Row(2475f, RowType.Gap),
        new Row(2525f, RowType.WalkerWall), new Row(2585f, RowType.LogWalker), new Row(2645f, RowType.Rock), new Row(2695f, RowType.Turret),
        new Row(2740f, RowType.WalkerColumn),
        new Row(2955f, RowType.WalkerWall), new Row(3015f, RowType.Gap), new Row(3065f, RowType.BatPair), new Row(3125f, RowType.TurretWalker),
        new Row(3185f, RowType.LogWalker), new Row(3245f, RowType.RockWalker), new Row(3345f, RowType.Gap), new Row(3395f, RowType.WalkerWall),
        // Final chase: the densest stretch, one breath in the middle, then the run to the ending.
        new Row(3525f, RowType.Turret), new Row(3575f, RowType.LogFull), new Row(3615f, RowType.Gap), new Row(3665f, RowType.BatPair),
        new Row(3725f, RowType.WalkerSlalom), new Row(3795f, RowType.Gap), new Row(3845f, RowType.RockWalker), new Row(3895f, RowType.WalkerWall),
        new Row(3945f, RowType.LogWalker), new Row(4005f, RowType.TurretWalker),
        new Row(4155f, RowType.WalkerWall), new Row(4205f, RowType.BatPair), new Row(4275f, RowType.Gap), new Row(4325f, RowType.LogWalker),
        new Row(4385f, RowType.TurretWalker), new Row(4485f, RowType.Gap), new Row(4535f, RowType.RockWalker), new Row(4585f, RowType.WalkerWall),
        new Row(4635f, RowType.Gap),
    };

    [Header("Blaster")]
    [Tooltip("Metres the giant falls back for every enemy the blaster downs.")]
    [SerializeField, Range(0f, 3f)] private float killReward = 0.35f;

    [Header("Pools")]
    [Tooltip("Copies of each spawned thing made at the start (behind the story comic), so the ride never instantiates.")]
    [SerializeField, Range(0, 24)] private int prewarmWalkers = 14;
    [SerializeField, Range(0, 12)] private int prewarmBats = 5;
    [SerializeField, Range(0, 8)] private int prewarmLogs = 3;
    [SerializeField, Range(0, 8)] private int prewarmRocks = 4;
    [SerializeField, Range(0, 8)] private int prewarmTurrets = 3;
    [SerializeField, Range(0, 40)] private int prewarmShells = 18;

    private enum State { Waiting, Intro, Running, Over, Finale }
    private State state = State.Waiting;
    private float introStart;
    private float rowsFrom;                // rows before this are left out (a resumed run's clear start)
    private int nextSurge;
    private float bestDistance;
    private System.Random rng;
    private Transform poolRoot;
    private readonly Dictionary<GameObject, Stack<GameObject>> pools = new Dictionary<GameObject, Stack<GameObject>>();
    private readonly Dictionary<GameObject, GameObject> origin = new Dictionary<GameObject, GameObject>();
    private readonly HashSet<GameObject> inPool = new HashSet<GameObject>();
    private readonly HashSet<RowType> hinted = new HashSet<RowType>();
    private float firstBatAbs = float.NaN, firstGapAbs = float.NaN, firstTurretAbs = float.NaN;
    private RowType firstTurretType = RowType.Turret;
    private string sceneName;
    private float startAbs;                 // 0, or the checkpoint this run resumed from
    private int nextCheckpoint;             // index in checkpointsAt of the next one to pass
    private readonly Dictionary<int, ChaseCheckpointGate> gates = new Dictionary<int, ChaseCheckpointGate>();

    /// <summary>True when this run resumed from a checkpoint (Retry after being caught).</summary>
    public bool Resumed => startAbs > 0f;

    public float Distance => bike != null ? ChaseWorld.Absolute(bike.transform.position.z) : 0f;

    private void Awake()
    {
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (bikeCamera == null) bikeCamera = FindAnyObjectByType<BikeCamera>();
        if (pursuer == null) pursuer = FindAnyObjectByType<PursuerController>();
        if (track == null) track = FindAnyObjectByType<ChaseTrack>();
        if (tutorial == null) tutorial = FindAnyObjectByType<ChaseTutorial>();
        if (hud == null) hud = FindAnyObjectByType<ChaseHUD>();
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
        if (blaster == null) blaster = FindAnyObjectByType<BikeBlaster>();
        if (finale == null) finale = FindAnyObjectByType<ChaseFinale>();
        ChaseWorld.ResetOffset();
        sceneName = gameObject.scene.name;
        SetUpResume();
        bestDistance = GameProgress.BestDistance(sceneName);
        rng = new System.Random(System.Environment.TickCount);
        poolRoot = new GameObject("ChasePool").transform;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(poolRoot.gameObject, gameObject.scene);
    }

    private void OnCaught()
    {
        if (hud != null) { hud.HidePrompt(); hud.HideCheckpoint(); hud.ShowCaught(); }
        if (bikeCamera != null) bikeCamera.ShowCatch();
    }

    /// <summary>The giant's charges on the clear stretches: the rider always gets a full boost to answer them.</summary>
    private void TickSurges(float d)
    {
        if (pursuer == null) return;
        pursuer.Forgiving = d < forgivingUntil;
        if (nextSurge >= SurgesAt.Length || d < SurgesAt[nextSurge]) return;
        nextSurge++;
        if (!pursuer.Surge(surgeDistance, surgeTime)) return;
        bike.RefillBoost();
        if (tutorial != null) tutorial.HintSurge();
    }

    private void OnEnable()
    {
        if (pursuer != null) pursuer.CaughtBike += OnCaught;
        if (bike != null) { bike.HitHazard += OnBikeHit; bike.FellIntoGap += OnBikeFell; }
        if (blaster != null) blaster.Downed += OnDowned;
    }

    private void OnDisable()
    {
        if (pursuer != null) pursuer.CaughtBike -= OnCaught;
        if (bike != null) { bike.HitHazard -= OnBikeHit; bike.FellIntoGap -= OnBikeFell; }
        if (blaster != null) blaster.Downed -= OnDowned;
    }

    private void Start()
    {
        Prewarm(walkerPrefab, prewarmWalkers);
        Prewarm(batPrefab, prewarmBats);
        Prewarm(logFullPrefab, prewarmLogs);
        Prewarm(logHalfPrefab, prewarmLogs);
        Prewarm(rockPrefab, prewarmRocks);
        Prewarm(gapMarkerPrefab, 4);
        Prewarm(turretPrefab, prewarmTurrets);
        Prewarm(shellPrefab, prewarmShells);
        Prewarm(checkpointGatePrefab, 2);
        if (finale != null) finale.Prepare(); // cuts its ravine before the road is built
        if (Resumed && game != null && game.Stats != null)
        {
            game.Stats.AddTime(LevelSession.CheckpointTime);
            game.Stats.AddDamage(LevelSession.CheckpointDamage);
        }
        if (track != null) track.Build(this, startAbs);
        if (pursuer != null) pursuer.PlaceBehind(pursuerStartDistance);
        if (bikeCamera != null) bikeCamera.HoldHero(heroCameraOffset, heroLookAt, heroFieldOfView);
        if (hud != null) hud.SetDistance(startAbs, bestDistance);
    }

    /// <summary>
    /// Retry after being caught: start the road at the last checkpoint reached in this run. The bike stays at its
    /// authored local position; only the world offset moves, so everything placed by absolute distance follows.
    /// </summary>
    private void SetUpResume()
    {
        float cp = LevelSession.Checkpoint;
        startAbs = 0f;
        nextCheckpoint = 0;
        if (cp > 0f && bike != null && System.Array.IndexOf(checkpointsAt, cp) >= 0)
        {
            startAbs = cp;
            ChaseWorld.StartAt(startAbs, bike.transform.position.z);
            rowsFrom = startAbs + checkpointClearRoad;
            // Threats met before this checkpoint were already introduced: no hint again.
            foreach (var row in Plan)
            {
                if (row.At >= startAbs) break;
                if (row.Type == RowType.Bat || row.Type == RowType.BatPair) hinted.Add(RowType.Bat);
                else if (row.Type == RowType.Turret || row.Type == RowType.TurretWalker) hinted.Add(RowType.Turret);
                else if (row.Type == RowType.Gap) hinted.Add(RowType.Gap);
            }
        }
        while (nextSurge < SurgesAt.Length && SurgesAt[nextSurge] <= startAbs + 20f) nextSurge++;
        while (nextCheckpoint < checkpointsAt.Length && checkpointsAt[nextCheckpoint] <= startAbs) nextCheckpoint++;
    }

    /// <summary>Records each checkpoint the bike rides through (never while crashed) and lights its gate.</summary>
    private void PassCheckpoints(float d)
    {
        while (nextCheckpoint < checkpointsAt.Length && d >= checkpointsAt[nextCheckpoint])
        {
            float cp = checkpointsAt[nextCheckpoint];
            var stats = game != null ? game.Stats : null;
            LevelSession.ReachCheckpoint(cp, stats != null ? stats.ElapsedTime : 0f, TotalKills, stats != null ? stats.DamageTaken : 0f);
            if (gates.TryGetValue(nextCheckpoint, out var gate) && gate != null && gate.isActiveAndEnabled) gate.MarkReached();
            if (hud != null) hud.ShowCheckpoint($"CHECKPOINT  ·  {cp:0} M");
            nextCheckpoint++;
        }
    }

    private void OnBikeHit(ChaseHazard h)
    {
        if (hud != null) hud.Flash();
        if (bikeCamera != null) bikeCamera.Shake(0.28f, 0.35f);
    }

    private void OnBikeFell()
    {
        if (hud != null) hud.Flash();
        if (bikeCamera != null) bikeCamera.Shake(0.4f, 0.5f);
    }

    private void OnDowned(ChaseTarget target)
    {
        if (pursuer != null) pursuer.Reward(killReward);
    }

    private void Update()
    {
        if (bike == null) return;
        switch (state)
        {
            case State.Waiting:
                // The story comic holds the level in a cinematic; gameplay starts when it hands over.
                if (game == null || !game.InCinematic) BeginIntro();
                break;
            case State.Intro:
                if (Time.time - introStart >= introDuration)
                {
                    state = State.Running;
                    if (tutorial != null)
                    {
                        if (Resumed) tutorial.SkipLessons();
                        else tutorial.Begin();
                    }
                }
                break;
        }

        if (state == State.Intro || state == State.Running)
        {
            float d = Distance;
            if (state == State.Running)
            {
                bike.TargetSpeed = SpeedAt(d);
                if (bike.CurrentMode == BikeController.Mode.Riding) TickSurges(d);
            }
            track.Tick(bike.transform.position.z);
            if (bike.transform.position.z > ChaseWorld.ShiftDistance) ChaseWorld.ShiftWorld(-ChaseWorld.ShiftDistance);
            if (tutorial != null)
            {
                if (!float.IsNaN(firstBatAbs) && firstBatAbs - d < 90f) { tutorial.HintNew(RowType.Bat); firstBatAbs = float.NaN; }
                if (!float.IsNaN(firstGapAbs) && firstGapAbs - d < 90f) { tutorial.HintNew(RowType.Gap); firstGapAbs = float.NaN; }
                if (!float.IsNaN(firstTurretAbs) && firstTurretAbs - d < 100f) { tutorial.HintNew(firstTurretType); firstTurretAbs = float.NaN; }
            }
            if (hud != null)
            {
                hud.SetDistance(d, Mathf.Max(bestDistance, d));
                hud.SetDanger(pursuer != null ? pursuer.Proximity : 0f, true);
                if (blaster != null) hud.SetBlaster(blaster.Heat01, blaster.IsOverheated, TotalKills);
                hud.SetBike(bike.BoostCharge, bike.Boosting, bike.BoostLocked, bike.Braking, bike.CurrentMode == BikeController.Mode.Riding);
            }
            if (bike.CurrentMode == BikeController.Mode.Crashed) EndRun(d);
            else if (bike.CurrentMode == BikeController.Mode.Riding)
            {
                PassCheckpoints(d);
                if (state == State.Running && finale != null && d >= finale.StartAt) BeginFinale(d);
            }
        }
        // The floating origin stays put during the ending; the road is still built until the bike takes off.
        else if (state == State.Finale && finale.RoadStillNeeded) track.Tick(bike.transform.position.z);
    }

    /// <summary>Enemies downed in this run, including those before the checkpoint it resumed from.</summary>
    private int TotalKills => (blaster != null ? blaster.Kills : 0) + (Resumed ? LevelSession.CheckpointKills : 0);

    /// <summary>The road's end is reached: the ending takes over.</summary>
    private void BeginFinale(float d)
    {
        if (!finale.Begin()) return;
        state = State.Finale;
        if (game != null && game.Stats != null) game.Stats.SetEnemiesDefeated(TotalKills);
        if (d > bestDistance) { bestDistance = d; GameProgress.RecordDistance(sceneName, d); }
        if (hud != null) { hud.HidePrompt(); hud.HideCheckpoint(); }
    }

    private void BeginIntro()
    {
        state = State.Intro;
        introStart = Time.time;
        bike.StartRiding(introSpeed);
        if (pursuer != null) pursuer.Active = true;
        if (bikeCamera != null) bikeCamera.SettleFrom(introDuration);
        if (Resumed && hud != null) hud.ShowCheckpoint($"FROM CHECKPOINT  ·  {startAbs:0} M", 3f);
    }

    private void EndRun(float d)
    {
        state = State.Over;
        if (d > bestDistance) { bestDistance = d; GameProgress.RecordDistance(sceneName, d); }
        if (hud != null) { hud.SetDistance(d, bestDistance); hud.HidePrompt(); hud.HideCheckpoint(); }
    }

    private float SpeedAt(float abs)
    {
        float k = Mathf.Clamp01(abs / topSpeedDistance);
        return Mathf.Lerp(startSpeed, topSpeed, k * k * (3f - 2f * k));
    }

    // ---------------------------------------------------------------- planning (IChasePlanner)

    public void PlanSegment(ChaseTrack.Segment seg)
    {
        float a0 = seg.AbsStart, a1 = seg.AbsEnd;
        for (int i = 0; i < checkpointsAt.Length; i++)
        {
            float cp = checkpointsAt[i];
            if (cp < a0 || cp >= a1 || checkpointGatePrefab == null) continue;
            var go = Spawn(seg, checkpointGatePrefab, cp, 0f, 0f, false);
            if (go != null && go.TryGetComponent(out ChaseCheckpointGate gate))
            {
                gate.Configure(cp, cp <= LevelSession.Checkpoint);
                gates[i] = gate;
            }
        }
        float rowsEnd = finale != null ? finale.ClearFrom : float.PositiveInfinity; // the clear road before the ending
        foreach (var row in Plan)
        {
            if (row.At >= a1 || row.At >= rowsEnd) break;
            if (row.At >= a0 && row.At >= rowsFrom) PlaceRow(seg, row.Type, row.At);
        }
    }

    public void ReleaseSegment(ChaseTrack.Segment seg)
    {
        foreach (var go in seg.Spawned) Release(go);
        seg.Spawned.Clear();
    }

    /// <summary>How far along the road a row reaches past its start (m).</summary>
    public static float Extent(RowType t) => t switch
    {
        RowType.WalkerColumn => 14f,
        RowType.WalkerSlalom => 20f,
        RowType.BatPair => 12f,
        RowType.LogWalker => 11f,
        RowType.TurretWalker => 9f,
        RowType.RockWalker => 6f,
        _ => 0f,
    };

    /// <summary>Lanes used for rows: three across the road.</summary>
    private static readonly float[] Lanes = { -3.2f, 0f, 3.2f };

    private float Jitter(float a) => ((float)rng.NextDouble() - 0.5f) * 2f * a;

    private void PlaceRow(ChaseTrack.Segment seg, RowType type, float z)
    {
        int free = rng.Next(3);
        switch (type)
        {
            case RowType.Walker:
                SpawnWalker(seg, z, Mathf.Clamp(Jitter(3.6f), -3.8f, 3.8f));
                break;
            case RowType.WalkerPair:
                for (int i = 0; i < 3; i++) if (i != free) SpawnWalker(seg, z + Jitter(1.5f), Lanes[i] + Jitter(0.4f));
                break;
            case RowType.WalkerWall:
                // Every lane blocked: shoot one down, or jump over.
                for (int i = 0; i < 3; i++) SpawnWalker(seg, z + Jitter(0.8f), Lanes[i] + Jitter(0.3f));
                break;
            case RowType.WalkerColumn:
            {
                int lane = rng.Next(3);
                for (int i = 0; i < 3; i++) SpawnWalker(seg, z + i * 7f, Lanes[lane] + Jitter(0.4f));
                break;
            }
            case RowType.WalkerSlalom:
            {
                int a = rng.Next(3), b = (a + 1 + rng.Next(2)) % 3;
                SpawnWalker(seg, z, Lanes[a] + Jitter(0.3f));
                SpawnWalker(seg, z + 10f, Lanes[b] + Jitter(0.3f));
                SpawnWalker(seg, z + 20f, Lanes[a] + Jitter(0.3f));
                break;
            }
            case RowType.LogFull:
                Spawn(seg, logFullPrefab, z, 0f, 90f + Jitter(8f));
                break;
            case RowType.LogHalf:
            {
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                Spawn(seg, logHalfPrefab, z, side * 2.7f, 90f + Jitter(6f));
                break;
            }
            case RowType.LogWalker:
                Spawn(seg, logFullPrefab, z, 0f, 90f + Jitter(6f));
                SpawnWalker(seg, z + 11f, Lanes[rng.Next(3)] + Jitter(0.4f));
                break;
            case RowType.Rock:
                Spawn(seg, rockPrefab, z, Lanes[rng.Next(3)] + Jitter(0.6f), (float)rng.NextDouble() * 360f);
                break;
            case RowType.Bat:
                SpawnBat(seg, z, rng.NextDouble() < 0.5 ? -1f : 1f);
                break;
            case RowType.BatPair:
            {
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                SpawnBat(seg, z, side);
                SpawnBat(seg, z + 12f, -side);
                break;
            }
            case RowType.Gap:
                seg.HasGap = true;
                seg.GapStart = z - 3.5f;
                seg.GapEnd = z + 3.5f;
                if (gapMarkerPrefab != null)
                    foreach (float sx in new[] { -1f, 1f }) Spawn(seg, gapMarkerPrefab, z - 10f, sx * (track.RoadHalfWidth + 0.8f), 0f, false);
                if (float.IsNaN(firstGapAbs) && hinted.Add(RowType.Gap)) firstGapAbs = z;
                break;
            case RowType.RockWalker:
            {
                int rockLane = (free + 1) % 3, walkerLane = (free + 2) % 3;
                Spawn(seg, rockPrefab, z, Lanes[rockLane] + Jitter(0.3f), (float)rng.NextDouble() * 360f);
                SpawnWalker(seg, z + 6f, Lanes[walkerLane] + Jitter(0.3f));
                break;
            }
            case RowType.Turret:
                SpawnTurret(seg, z, rng.NextDouble() < 0.5 ? -1f : 1f, type);
                break;
            case RowType.TurretWalker:
            {
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                SpawnTurret(seg, z, side, type);
                SpawnWalker(seg, z + 9f, Lanes[side < 0f ? 0 : 2] + Jitter(0.3f)); // in the lane nearest the turret
                break;
            }
        }
    }

    // ---------------------------------------------------------------- spawning (pooled)

    private GameObject Spawn(ChaseTrack.Segment seg, GameObject prefab, float absZ, float x, float yaw, bool hazard = true)
    {
        var go = Get(prefab);
        if (go == null) return null;
        go.transform.SetPositionAndRotation(new Vector3(x, 0f, ChaseWorld.Local(absZ)), Quaternion.Euler(0f, yaw, 0f));
        if (hazard && go.TryGetComponent(out ChaseHazard h)) h.ResetHazard();
        seg.Spawned.Add(go);
        return go;
    }

    private void SpawnWalker(ChaseTrack.Segment seg, float absZ, float x)
    {
        var go = Get(walkerPrefab);
        if (go == null) return;
        var pos = new Vector3(x, 0.05f, ChaseWorld.Local(absZ));
        var rot = Quaternion.Euler(0f, 180f, 0f);
        if (go.TryGetComponent(out EnemyChaser chaser)) chaser.Respawn(pos, rot);
        else go.transform.SetPositionAndRotation(pos, rot);
        if (go.TryGetComponent(out ChaseHazard h)) h.ResetHazard();
        if (go.TryGetComponent(out ChaseTarget t)) t.ResetTarget();
        seg.Spawned.Add(go);
    }

    private void SpawnBat(ChaseTrack.Segment seg, float absZ, float side)
    {
        var go = Get(batPrefab);
        if (go == null) return;
        seg.Spawned.Add(go);
        if (go.TryGetComponent(out ChaseBat bat)) bat.Configure(bike, ChaseWorld.Local(absZ), side);
        if (float.IsNaN(firstBatAbs) && hinted.Add(RowType.Bat)) firstBatAbs = absZ;
    }

    private void SpawnTurret(ChaseTrack.Segment seg, float absZ, float side, RowType type)
    {
        var go = Get(turretPrefab);
        if (go == null) return;
        seg.Spawned.Add(go);
        float x = side * (track.RoadHalfWidth + 2.3f);
        float localZ = ChaseWorld.Local(absZ);
        var pos = new Vector3(x, track.SurfaceHeight(x, localZ), localZ);
        if (go.TryGetComponent(out ChaseTurret turret)) turret.Configure(bike, this, pos);
        else go.transform.position = pos;
        if (float.IsNaN(firstTurretAbs) && hinted.Add(RowType.Turret)) { firstTurretAbs = absZ; firstTurretType = type; }
    }

    /// <summary>Borrows a pooled object (turret shells).</summary>
    public GameObject Rent(GameObject prefab) => Get(prefab);

    /// <summary>Returns a borrowed object to its pool.</summary>
    public void Return(GameObject go) => Release(go);

    /// <summary>Fills a pool up front with inactive copies (no instantiation during the ride).</summary>
    private void Prewarm(GameObject prefab, int count)
    {
        if (prefab == null || count <= 0) return;
        if (!pools.TryGetValue(prefab, out var stack)) pools[prefab] = stack = new Stack<GameObject>();
        for (int i = stack.Count; i < count; i++)
        {
            var go = Instantiate(prefab, poolRoot);
            origin[go] = prefab;
            go.SetActive(false);
            stack.Push(go);
            inPool.Add(go);
        }
    }

    private GameObject Get(GameObject prefab)
    {
        if (prefab == null) return null;
        if (!pools.TryGetValue(prefab, out var stack)) pools[prefab] = stack = new Stack<GameObject>();
        GameObject go = null;
        while (stack.Count > 0 && go == null) go = stack.Pop();
        if (go == null)
        {
            go = Instantiate(prefab, poolRoot);
            origin[go] = prefab;
        }
        inPool.Remove(go);
        // Back to the prefab's size before switching it on: dead walkers and turrets shrink themselves away, and a
        // walker's CharacterController must not be re-enabled at (almost) zero scale.
        go.transform.localScale = prefab.transform.localScale;
        go.SetActive(true);
        return go;
    }

    /// <summary>
    /// Back to its pool (once: an enemy that switched itself off after dying or flying away is still returned when its
    /// segment is recycled, but never pushed twice).
    /// </summary>
    private void Release(GameObject go)
    {
        if (go == null || inPool.Contains(go)) return;
        go.SetActive(false);
        if (origin.TryGetValue(go, out var prefab) && pools.TryGetValue(prefab, out var stack)) { stack.Push(go); inPool.Add(go); }
    }
}
