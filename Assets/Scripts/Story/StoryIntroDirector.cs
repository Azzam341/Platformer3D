using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plays a level's story intro (a <see cref="ComicSequence"/>) when the level starts, then hands the level over to
/// gameplay. Chapter 01 has two: part 1 (the lab, up to the robot waking) opens SciFiFacility, part 2 (out into the
/// night, the forest, the gun) opens ForestEscape. By default an intro plays whenever its level starts a new run
/// (New Game from the title, Next Level, Replay) and not when the level reloads for a Retry or Restart. While the comic runs the level is held in a cinematic (<see cref="GameStateManager.BeginCinematic"/>):
/// no player input, no pause menu, timer stopped, HUD hidden, the scene's ambience silent and the 3D camera not
/// rendering the world. The comic's story events drive the hand-over:
///   • Prepare World  — the 3D camera renders again (still hidden behind the comic), so the reveal does not hitch;
///   • Gun Unlock     — the gun becomes a permanent unlock (<see cref="GameProgress.UnlockGun"/>) and the robot is armed
///                      (only in an intro set to Unlocks Gun);
///   • Reveal World   — the comic dissolves into the level: the camera settles from a front view to behind the robot
///                      and the scene's ambience fades back in;
///   • Gameplay Start — control returns, the HUD and deferred tutorial prompts come back, the intro is marked as seen.
/// Skipping fires the same events (flagged as skipped), and if the comic ends without them the director finishes the
/// hand-over itself, so the level always starts playable (and armed, in an intro that unlocks the gun).
/// The sequence is loaded from Resources only when it plays: once seen, the level never loads the comic's art.
/// </summary>
[DefaultExecutionOrder(200)] // LateUpdate after ThirdPersonCamera (0), to blend the camera's final pose
public class StoryIntroDirector : MonoBehaviour
{
    // EveryNewRun is last so the values saved in scenes keep their meaning.
    public enum PlayRule { FirstTimeOnly, Always, Never, EveryNewRun }

    [Header("Sequence")]
    [Tooltip("EveryNewRun: whenever the level starts a new run (New Game, Next Level, Replay), not on Retry or Restart. " +
             "FirstTimeOnly: until it has been seen (or skipped) once. Always: every time the level loads (development). Never: off.")]
    [SerializeField] private PlayRule playRule = PlayRule.EveryNewRun;
    [Tooltip("Path of the ComicSequence inside a Resources folder (without extension).")]
    [SerializeField] private string sequenceResource = "StorySequences/Chapter01_Part2_Forest";
    [Tooltip("Remembered in GameProgress once the intro has been seen.")]
    [SerializeField] private string introId = "chapter01_part2_forest";
    [Tooltip("On: this intro is where the gun is found. Its Gun Unlock event unlocks the gun for good and arms the robot, " +
             "and the level always starts armed. Off (an intro before the gun is found): the gun is never touched.")]
    [SerializeField] private bool unlocksGun = true;
    [SerializeField] private ComicPlayer player;

    [Header("Level (found automatically if empty)")]
    [SerializeField] private GameStateManager game;
    [SerializeField] private PlayerController playerCharacter;
    [SerializeField] private PlayerWeaponMode weaponMode;
    [SerializeField] private ThirdPersonCamera cameraRig;
    [Tooltip("Screen canvases hidden until gameplay starts (the HUD).")]
    [SerializeField] private Canvas[] hideUntilGameplay = System.Array.Empty<Canvas>();
    [Tooltip("Components that must not start until gameplay starts (tutorial prompts run on timers).")]
    [SerializeField] private Behaviour[] deferUntilGameplay = System.Array.Empty<Behaviour>();

    [Header("Story events")]
    [SerializeField] private string prepareWorldEvent = "PrepareWorld";
    [SerializeField] private string gunUnlockEvent = "WeaponActivated";
    [SerializeField] private string revealWorldEvent = "RevealWorld";
    [SerializeField] private string gameplayStartEvent = "GameplayStart";

    [Header("Hand-over")]
    [Tooltip("Seconds for the camera to settle from the front view to its normal place behind the robot.")]
    [SerializeField, Range(0.2f, 5f)] private float cameraSettleTime = 2.4f;
    [Tooltip("Start of the settle, around the robot: yaw from behind (180 = facing it), pitch, distance.")]
    [SerializeField] private Vector3 heroOrbit = new Vector3(155f, 6f, 2.7f);
    [Tooltip("Point the hero view looks at, above the robot's feet.")]
    [SerializeField, Range(0f, 2f)] private float heroFocusHeight = 1.0f;
    [Tooltip("Seconds for the scene's ambience to fade back in after the reveal.")]
    [SerializeField, Range(0f, 6f)] private float ambienceFadeIn = 2.5f;

    private bool playing, prepared, revealed, handedOver;
    private ComicSequence loaded;
    private Camera worldCamera;
    private int savedMask;
    private CameraClearFlags savedClear;
    private Color savedBackground;
    private readonly List<AudioSource> duckedSources = new List<AudioSource>();
    private readonly List<float> duckedVolumes = new List<float>();
    private readonly List<Canvas> hiddenCanvases = new List<Canvas>();
    private float settleStart = -1f, audioStart = -1f;

    /// <summary>True from the moment the intro starts until control is handed to the player.</summary>
    public bool IsRunning => playing && !handedOver;

    private void Awake()
    {
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
        if (playerCharacter == null) playerCharacter = FindAnyObjectByType<PlayerController>();
        if (weaponMode == null && playerCharacter != null) weaponMode = playerCharacter.GetComponent<PlayerWeaponMode>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        if (player == null) player = GetComponentInChildren<ComicPlayer>(true);

        // Settings > Gameplay > Story scenes: Skip starts the level straight away (the gun is still given).
        bool wanted = GameSettings.Current.storyScenes == 0 && (playRule == PlayRule.Always
                      || (playRule == PlayRule.FirstTimeOnly && !GameProgress.HasSeen(introId))
                      || (playRule == PlayRule.EveryNewRun && LevelSession.IsRunStart(gameObject.scene.name)));
        if (wanted && player != null)
        {
            loaded = Resources.Load<ComicSequence>(sequenceResource);
            if (loaded == null) Debug.LogError($"StoryIntroDirector: no ComicSequence at Resources/{sequenceResource}; the level starts without its intro.", this);
        }
        playing = loaded != null;
        // Tutorial prompts and the like must not run their timers under the comic: their Start waits until enabled.
        if (playing) foreach (var b in deferUntilGameplay) if (b != null) b.enabled = false;
    }

    private void Start()
    {
        if (!playing || game == null || !game.BeginCinematic())
        {
            if (playing) Debug.LogWarning("StoryIntroDirector: the level could not enter a cinematic; skipping the intro.", this);
            playing = false;
            loaded = null;
            foreach (var b in deferUntilGameplay) if (b != null) b.enabled = true;
            ArmPlayer(); // in the level where the gun is found, a level started without its intro starts armed
            return;
        }

        foreach (var c in hideUntilGameplay)
            if (c != null && c.enabled) { c.enabled = false; hiddenCanvases.Add(c); }
        DuckSceneAudio();
        HideWorld();
        player.StoryEvent += OnStoryEvent;
        player.Finished += OnFinished;
        player.Play(loaded);
    }

    private void OnDestroy()
    {
        if (player != null)
        {
            player.StoryEvent -= OnStoryEvent;
            player.Finished -= OnFinished;
        }
    }

    private void OnStoryEvent(string id, bool skipped)
    {
        if (id == prepareWorldEvent) ShowWorld();
        else if (id == gunUnlockEvent) ArmPlayer();
        else if (id == revealWorldEvent) Reveal(skipped);
        else if (id == gameplayStartEvent) HandOver();
    }

    private void OnFinished()
    {
        // Whatever the sequence contained, the level must end up playable (and armed, if this intro gives the gun).
        ArmPlayer();
        Reveal(true);
        HandOver();
        player.StoryEvent -= OnStoryEvent;
        player.Finished -= OnFinished;
        StartCoroutine(ReleaseSequenceLater());
    }

    private System.Collections.IEnumerator ReleaseSequenceLater()
    {
        yield return new WaitForSecondsRealtime(0.5f); // the comic's UI is destroyed at the end of the frame
        ReleaseSequence();
    }

    // ---------------------------------------------------------------- hand-over steps

    private void ArmPlayer()
    {
        if (!unlocksGun) return;
        GameProgress.UnlockGun();
        if (weaponMode != null) weaponMode.SetMode(PlayerWeaponMode.CombatMode.Gun, false); // silent: behind the comic
    }

    private void HideWorld()
    {
        // Levels without the platformer camera (the motorcycle chase) hide the main camera instead.
        worldCamera = cameraRig != null ? cameraRig.GetComponent<Camera>() : Camera.main;
        if (worldCamera == null) return;
        // Behind an opaque comic the world need not be drawn: saves GPU on phones and in browsers.
        savedMask = worldCamera.cullingMask;
        savedClear = worldCamera.clearFlags;
        savedBackground = worldCamera.backgroundColor;
        worldCamera.cullingMask = 0;
        worldCamera.clearFlags = CameraClearFlags.SolidColor;
        worldCamera.backgroundColor = Color.black;
    }

    private void ShowWorld()
    {
        if (prepared) return;
        prepared = true;
        if (worldCamera == null) return;
        worldCamera.cullingMask = savedMask;
        worldCamera.clearFlags = savedClear;
        worldCamera.backgroundColor = savedBackground;
    }

    private void Reveal(bool skipped)
    {
        if (revealed) return;
        revealed = true;
        ShowWorld();
        ArmPlayer();
        if (cameraRig != null) cameraRig.SnapBehindTarget();
        settleStart = skipped ? -1f : Time.unscaledTime; // a skip lands straight behind the robot
        audioStart = Time.unscaledTime;
    }

    private void HandOver()
    {
        if (handedOver) return;
        handedOver = true;
        foreach (var c in hiddenCanvases) if (c != null) c.enabled = true;
        hiddenCanvases.Clear();
        foreach (var b in deferUntilGameplay) if (b != null) b.enabled = true;
        if (game != null) game.EndCinematic();
        GameProgress.MarkSeen(introId);
    }

    private void ReleaseSequence()
    {
        // The comic's art is only needed once: let it leave memory.
        if (loaded == null) return;
        var textures = new HashSet<Texture2D>();
        foreach (var page in loaded.pages)
            foreach (var panel in page.panels)
            {
                if (panel.art != null) textures.Add(panel.art);
                foreach (var l in panel.layers) if (l.texture != null) textures.Add(l.texture);
            }
        loaded = null;
        foreach (var t in textures) Resources.UnloadAsset(t);
    }

    // ---------------------------------------------------------------- scene ambience

    private void DuckSceneAudio()
    {
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude))
        {
            if (s == null || s.transform.IsChildOf(transform)) continue;
            if (!s.loop || !(s.isPlaying || s.playOnAwake)) continue;
            if (s.GetComponentInParent<MusicPlayer>() != null) continue; // waits for the story by itself
            duckedSources.Add(s);
            duckedVolumes.Add(s.volume);
            s.volume = 0f;
        }
    }

    private void Update()
    {
        if (audioStart < 0f || duckedSources.Count == 0) return;
        float k = ambienceFadeIn > 0f ? Mathf.Clamp01((Time.unscaledTime - audioStart) / ambienceFadeIn) : 1f;
        for (int i = 0; i < duckedSources.Count; i++)
            if (duckedSources[i] != null) duckedSources[i].volume = duckedVolumes[i] * k;
        if (k >= 1f) { duckedSources.Clear(); duckedVolumes.Clear(); audioStart = -1f; }
    }

    // ---------------------------------------------------------------- camera settle

    private void LateUpdate()
    {
        if (settleStart < 0f || cameraRig == null || playerCharacter == null) return;
        float k = Mathf.Clamp01((Time.unscaledTime - settleStart) / cameraSettleTime);
        if (k >= 1f) { settleStart = -1f; return; }
        float e = k * k * k * (k * (6f * k - 15f) + 10f); // smootherstep

        Transform cam = cameraRig.transform;
        Vector3 focus = playerCharacter.transform.position + Vector3.up * heroFocusHeight;
        // The camera's own pose this frame, expressed as an orbit around the same focus.
        Vector3 rel = cam.position - focus;
        float dist = rel.magnitude;
        if (dist < 0.01f) return;
        float camYaw = Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg + 180f;
        float camPitch = Mathf.Asin(Mathf.Clamp(rel.y / dist, -1f, 1f)) * Mathf.Rad2Deg;

        float heroYaw = playerCharacter.transform.eulerAngles.y + heroOrbit.x;
        float yaw = Mathf.LerpAngle(heroYaw, camYaw, e);
        float pitch = Mathf.Lerp(heroOrbit.y, camPitch, e);
        float d = Mathf.Lerp(heroOrbit.z, dist, e);
        Quaternion orbit = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pos = focus + orbit * Vector3.back * ShortenForWalls(focus, orbit * Vector3.back, d);
        Quaternion look = Quaternion.LookRotation(focus - pos, Vector3.up);
        float blend = e * e;
        cam.SetPositionAndRotation(Vector3.Lerp(pos, cam.position, blend), Quaternion.Slerp(look, cam.rotation, blend));
    }

    private float ShortenForWalls(Vector3 from, Vector3 dir, float distance)
    {
        int mask = Physics.DefaultRaycastLayers & ~(1 << 2); // not the invisible boundary walls (Ignore Raycast)
        var hits = Physics.SphereCastAll(from, 0.2f, dir, distance, mask, QueryTriggerInteraction.Ignore);
        float best = distance;
        foreach (var h in hits)
        {
            if (h.transform.IsChildOf(playerCharacter.transform)) continue;
            if (h.distance > 0f && h.distance < best) best = h.distance;
        }
        return Mathf.Max(0.8f, best - 0.1f);
    }
}
