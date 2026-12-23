using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Runs the motorcycle chase (Chapter 02):
///   1. Waits while the story comic plays (the level is in a cinematic: no input, the bike parked, the camera held on
///      a hero framing that matches the comic's last panel, the giant right behind).
///   2. Adjustment period (<see cref="introDuration"/>, about 2.5 s): the bike rolls off at a gentle speed, the camera
///      settles into the chase view, nothing is on the road.
///   3. Tutorial stretch: steering on a clear road, one log across the road to jump, one walker to steer around, then a
///      wall of walkers across the whole road to blast through with the bike's blaster (<see cref="ChaseTutorial"/>
///      shows each prompt as its obstacle comes into view).
///   4. Endless chase: every new road segment (built far ahead, inside the fog) gets rows of encounters following the
///      level-design progression — walkers (single, pairs, columns, slaloms); then logs with walkers and walls; then
///      bats; then roadside turrets; then rocks and ravines (hazards); then everything mixed — each new kind first met
///      alone, with a reaction window that shrinks slowly (spacing = speed x reaction time, never under a minimum).
///      Between rows a single "filler" enemy appears more and more often, so the road is rarely empty. Every row
///      leaves a way through: a free lane, a jump, or a walker the blaster can shoot. Speed rises with distance.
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
    [Tooltip("Where Retry resumes after being caught. Defaults: the starts of the logs, turrets and mixed stages.")]
    [SerializeField] private float[] checkpointsAt = { 1100f, 1900f, 2800f };
    [Tooltip("Road kept clear ahead of a resumed run while the bike gets up to speed (m).")]
    [SerializeField, Range(40f, 300f)] private float checkpointClearRoad = 130f;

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

    [Header("Tutorial stretch (absolute metres)")]
    [SerializeField] private float tutorialLogAt = 300f;
    [SerializeField] private float tutorialWalkerAt = 480f;
    [Tooltip("A wall of walkers across the whole road: the blaster lesson.")]
    [SerializeField] private float tutorialWallAt = 650f;
    [SerializeField] private float freePlayFrom = 760f;

    [Header("Progression (absolute metres where each stage starts)")]
    [SerializeField] private float logsFrom = 1100f;
    [SerializeField] private float batsFrom = 1500f;
    [SerializeField] private float turretsFrom = 1900f;
    [SerializeField] private float hazardsFrom = 2300f;
    [SerializeField] private float mixedFrom = 2800f;

    [Header("Density")]
    [Tooltip("Seconds between encounter rows at the start of free play, and at full difficulty.")]
    [SerializeField] private Vector2 reactionTime = new Vector2(2.1f, 1.25f);
    [SerializeField, Range(500f, 20000f)] private float reactionRampDistance = 5000f;
    [SerializeField, Range(10f, 80f)] private float minSpacing = 22f;
    [Tooltip("Extra spacing after the first encounter of a new kind (it is met alone).")]
    [SerializeField, Range(1f, 3f)] private float newKindSpacing = 1.5f;
    [Tooltip("Chance of a single filler enemy between two rows, at the start of free play and at full difficulty.")]
    [SerializeField] private Vector2 fillerChance = new Vector2(0.45f, 0.85f);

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
    private float nextRowAbs = -1f;
    private float bestDistance;
    private System.Random rng;
    private Transform poolRoot;
    private readonly Dictionary<GameObject, Stack<GameObject>> pools = new Dictionary<GameObject, Stack<GameObject>>();
    private readonly Dictionary<GameObject, GameObject> origin = new Dictionary<GameObject, GameObject>();
    private readonly HashSet<GameObject> inPool = new HashSet<GameObject>();
    private readonly HashSet<RowType> introduced = new HashSet<RowType>();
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

    private void OnEnable()
    {
        if (bike != null) { bike.HitHazard += OnBikeHit; bike.FellIntoGap += OnBikeFell; }
        if (blaster != null) blaster.Downed += OnDowned;
    }

    private void OnDisable()
    {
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
        if (tutorial != null) tutorial.SetObstacles(tutorialLogAt, tutorialWalkerAt, tutorialWallAt);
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
            nextRowAbs = startAbs + checkpointClearRoad;
            // Threats met before this checkpoint were already introduced: no hint again.
            if (batsFrom < startAbs) hinted.Add(RowType.Bat);
            if (turretsFrom < startAbs) hinted.Add(RowType.Turret);
            if (hazardsFrom < startAbs) hinted.Add(RowType.Gap);
        }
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
            if (state == State.Running) bike.TargetSpeed = SpeedAt(d);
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
            }
            if (bike.CurrentMode == BikeController.Mode.Crashed) EndRun(d);
            else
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

    private float Difficulty(float abs) => Mathf.Clamp01((abs - freePlayFrom) / reactionRampDistance);

    private float Spacing(float abs) => Mathf.Max(minSpacing, SpeedAt(abs) * Mathf.Lerp(reactionTime.x, reactionTime.y, Difficulty(abs)));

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
        if (tutorialLogAt >= a0 && tutorialLogAt < a1) Spawn(seg, logFullPrefab, tutorialLogAt, 0f, 90f);
        if (tutorialWalkerAt >= a0 && tutorialWalkerAt < a1) SpawnWalker(seg, tutorialWalkerAt, 0.4f);
        if (tutorialWallAt >= a0 && tutorialWallAt < a1) PlaceRow(seg, RowType.WalkerWall, tutorialWallAt);
        if (a1 <= freePlayFrom) return;
        if (nextRowAbs < freePlayFrom) nextRowAbs = freePlayFrom + 25f;
        float rowsEnd = finale != null ? finale.ClearFrom : float.PositiveInfinity;
        while (nextRowAbs < a1 - 4f)
        {
            if (nextRowAbs >= rowsEnd) return; // the clear road before the ending
            if (nextRowAbs < a0 + 4f) { nextRowAbs = a0 + 4f; continue; }
            float z = nextRowAbs;
            var type = Choose(z);
            if (type == RowType.Gap && (z < a0 + 6f || z > a1 - 6f || seg.HasGap)) type = RowType.Rock;
            // A long row must fit in this segment (the ground beyond it is not built yet): fall back to a short one.
            if (z + Extent(type) > a1 - 3f) type = Compact(z);
            bool first = introduced.Add(type);
            PlaceRow(seg, type, z);
            float spacing = Spacing(z);
            nextRowAbs = z + Extent(type) + spacing * (first ? newKindSpacing : 1f);
            // A single filler enemy in the gap before the next row (never right after a new kind, never by a ravine).
            if (!first && rng.NextDouble() < Mathf.Lerp(fillerChance.x, fillerChance.y, Difficulty(z)))
            {
                float fz = z + Extent(type) + spacing * 0.5f;
                if (fz < a1 - 3f && fz < nextRowAbs - 8f && !(seg.HasGap && fz > seg.GapStart - 8f && fz < seg.GapEnd + 6f))
                    PlaceFiller(seg, fz);
            }
        }
    }

    public void ReleaseSegment(ChaseTrack.Segment seg)
    {
        foreach (var go in seg.Spawned) Release(go);
        seg.Spawned.Clear();
    }

    private RowType Choose(float abs)
    {
        float r = (float)rng.NextDouble();
        if (abs < logsFrom)
            return Pick(r, (RowType.Walker, 0.2f), (RowType.WalkerPair, 0.3f), (RowType.WalkerColumn, 0.25f), (RowType.WalkerSlalom, 0.25f));
        if (abs < batsFrom)
            return Pick(r, (RowType.LogFull, 0.18f), (RowType.LogHalf, 0.14f), (RowType.LogWalker, 0.2f), (RowType.WalkerPair, 0.14f),
                           (RowType.WalkerWall, 0.14f), (RowType.WalkerSlalom, 0.1f), (RowType.WalkerColumn, 0.1f));
        if (abs < turretsFrom)
            return Pick(r, (RowType.Bat, 0.22f), (RowType.BatPair, 0.14f), (RowType.LogWalker, 0.12f), (RowType.LogHalf, 0.1f),
                           (RowType.WalkerPair, 0.14f), (RowType.WalkerColumn, 0.1f), (RowType.WalkerWall, 0.1f), (RowType.WalkerSlalom, 0.08f));
        if (abs < hazardsFrom)
            return Pick(r, (RowType.Turret, 0.26f), (RowType.TurretWalker, 0.14f), (RowType.Bat, 0.12f), (RowType.BatPair, 0.08f),
                           (RowType.WalkerSlalom, 0.12f), (RowType.WalkerWall, 0.1f), (RowType.LogFull, 0.08f), (RowType.LogWalker, 0.1f));
        if (abs < mixedFrom)
            return Pick(r, (RowType.Rock, 0.18f), (RowType.Gap, 0.16f), (RowType.RockWalker, 0.14f), (RowType.Turret, 0.12f),
                           (RowType.BatPair, 0.1f), (RowType.LogWalker, 0.1f), (RowType.WalkerPair, 0.1f), (RowType.WalkerWall, 0.1f));
        return Pick(r, (RowType.Walker, 0.05f), (RowType.WalkerPair, 0.08f), (RowType.WalkerWall, 0.08f), (RowType.WalkerColumn, 0.07f),
                       (RowType.WalkerSlalom, 0.08f), (RowType.LogFull, 0.07f), (RowType.LogHalf, 0.05f), (RowType.LogWalker, 0.08f),
                       (RowType.Rock, 0.06f), (RowType.RockWalker, 0.08f), (RowType.Bat, 0.06f), (RowType.BatPair, 0.07f),
                       (RowType.Gap, 0.07f), (RowType.Turret, 0.06f), (RowType.TurretWalker, 0.08f));
    }

    /// <summary>A short row for the end of a segment, from the kinds already in play at <paramref name="abs"/>.</summary>
    private RowType Compact(float abs)
    {
        float r = (float)rng.NextDouble();
        if (abs < logsFrom) return r < 0.5f ? RowType.Walker : RowType.WalkerPair;
        if (abs < hazardsFrom) return r < 0.4f ? RowType.WalkerPair : r < 0.7f ? RowType.LogHalf : RowType.WalkerWall;
        return r < 0.35f ? RowType.Rock : r < 0.7f ? RowType.WalkerPair : RowType.WalkerWall;
    }

    /// <summary>How far along the road a row reaches past its start (m).</summary>
    private static float Extent(RowType t) => t switch
    {
        RowType.WalkerColumn => 14f,
        RowType.WalkerSlalom => 20f,
        RowType.BatPair => 12f,
        RowType.LogWalker => 11f,
        RowType.TurretWalker => 9f,
        RowType.RockWalker => 6f,
        _ => 0f,
    };

    private static RowType Pick(float r, params (RowType t, float w)[] options)
    {
        float total = 0f;
        foreach (var o in options) total += o.w;
        r *= total;
        foreach (var o in options) { if (r < o.w) return o.t; r -= o.w; }
        return options[options.Length - 1].t;
    }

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

    /// <summary>One enemy between rows: a walker in a lane, or (later) a half log or a rock at one side.</summary>
    private void PlaceFiller(ChaseTrack.Segment seg, float z)
    {
        float r = (float)rng.NextDouble();
        if (z >= hazardsFrom && r < 0.15f) Spawn(seg, rockPrefab, z, Lanes[rng.Next(2) * 2] + Jitter(0.4f), (float)rng.NextDouble() * 360f);
        else if (z >= logsFrom && r < 0.3f) Spawn(seg, logHalfPrefab, z, (rng.NextDouble() < 0.5 ? -1f : 1f) * 2.7f, 90f + Jitter(6f));
        else SpawnWalker(seg, z, Lanes[rng.Next(3)] + Jitter(0.6f));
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
