using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

/// <summary>
/// The background music: one looping track per level (Resources/Audio/Music, sources and licences in CREDITS.txt there).
/// Creates itself before the first scene and lives across scenes with a single AudioSource, so two tracks can never
/// overlap. It fades out before another track starts, waits (silent) while a story comic is on screen, keeps playing
/// through a Retry of the same level, gets quieter on the Game Over and results screens, and stops with the pause menu
/// like every other sound. Volume: Settings > Audio > Music (the GameMixer's Music group).
/// </summary>
public class MusicPlayer : MonoBehaviour
{
    private const string Folder = "Audio/Music/";
    private const float FadeOut = 0.8f, FadeIn = 2f;      // seconds
    private const float MenuLevel = 0.35f;                // share left on Game Over / results

    private static MusicPlayer instance;

    private AudioSource source;
    private string wanted = "";      // track of the current scene ("" = none)
    private string playing = "";
    private float level;             // mix level of the current track
    private GameStateManager game;
    private StoryIntroDirector intro;

    /// <summary>The track that is playing now ("" = silence).</summary>
    public static string Playing => instance != null && instance.source.isPlaying ? instance.playing : "";

    private static (string track, float volume) TrackOf(string scene) => scene switch
    {
        "SciFiFacility" => ("music_lab", 0.55f),
        "ForestEscape" => ("music_forest", 0.4f),
        "ForestChase" => ("music_chase", 0.5f),
        _ => ("", 0f),
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("[Music]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<MusicPlayer>();
    }

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.priority = 0; // never dropped when many effects play
        source.volume = 0f;
        var mixer = Resources.Load<AudioMixer>("Audio/GameMixer");
        if (mixer != null)
            foreach (var group in mixer.FindMatchingGroups("Music"))
                if (group.name == "Music") source.outputAudioMixerGroup = group;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Additive) return; // not "!= Single": the Editor reports its own value for the first scene
        (wanted, level) = TrackOf(scene.name);
        game = FindAnyObjectByType<GameStateManager>();
        intro = FindAnyObjectByType<StoryIntroDirector>();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool story = intro != null && intro.IsRunning;
        bool right = playing == wanted && wanted != "";
        float target = 0f;
        if (right && !story)
        {
            target = level;
            if (game != null && (game.State == GameState.GameOver || game.State == GameState.Victory)) target *= MenuLevel;
        }
        source.volume = Mathf.MoveTowards(source.volume, target, dt * Mathf.Max(level, 0.4f) / (target > source.volume ? FadeIn : FadeOut));

        if (right || source.volume > 0.001f) return;
        // Faded out: swap. The next track loads now (streamed, so this is quick) and starts once the story is over.
        if (source.isPlaying) source.Stop();
        source.clip = null;
        playing = "";
        if (wanted == "" || story) return;
        source.clip = Resources.Load<AudioClip>(Folder + wanted);
        if (source.clip == null) { Debug.LogWarning($"MusicPlayer: {Folder + wanted} not found"); wanted = ""; return; }
        playing = wanted;
        source.Play();
    }
}
