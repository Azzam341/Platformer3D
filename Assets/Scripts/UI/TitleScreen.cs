using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Title screen: Play loads the game scene, Quit exits (stops Play mode in the Editor).
/// Works with mouse/touch and with keyboard/gamepad navigation (Play is selected on start).
/// </summary>
public class TitleScreen : MonoBehaviour
{
    [Tooltip("Scene loaded by Play. Must be in File > Build Profiles scene list.")]
    [SerializeField] private string gameScene = "Demo";
    [SerializeField] private Button playButton;
    [SerializeField] private Button quitButton;

    private void Awake()
    {
        // The game scene locks the cursor; make sure it is usable here.
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 1f;

        // Quitting isn't possible in a browser tab.
        if (quitButton != null && Application.platform == RuntimePlatform.WebGLPlayer)
            quitButton.gameObject.SetActive(false);
    }

    private void OnEnable()
    {
        if (playButton != null) playButton.onClick.AddListener(Play);
        if (quitButton != null) quitButton.onClick.AddListener(Quit);
    }

    private void OnDisable()
    {
        if (playButton != null) playButton.onClick.RemoveListener(Play);
        if (quitButton != null) quitButton.onClick.RemoveListener(Quit);
    }

    private void Start()
    {
        if (playButton != null && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(playButton.gameObject);
    }

    /// <summary>New game: a fresh run of the game scene, loaded with a fade.</summary>
    public void Play()
    {
        if (SceneLoader.IsLoading) return;
        LevelSession.Reset();
        SceneLoader.Load(gameScene);
    }

    public void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
