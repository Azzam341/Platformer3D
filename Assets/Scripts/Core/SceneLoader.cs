using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Every scene change goes through <see cref="Load"/>: fade to black, reset global state (time scale,
/// audio pause, hitstop), load the scene asynchronously, then fade back in. A "Loading..." label appears
/// only if loading takes noticeably long. The loader creates itself on first use (no prefab or scene
/// setup needed) and lives across scenes. Fades run on unscaled time, so they work from a paused menu.
/// </summary>
public class SceneLoader : MonoBehaviour
{
    private static SceneLoader instance;

    [SerializeField, Range(0f, 2f)] private float fadeOutDuration = 0.35f;
    [SerializeField, Range(0f, 2f)] private float fadeInDuration = 0.35f;
    [Tooltip("Seconds of black screen before the 'Loading...' label appears (fast loads never show it).")]
    [SerializeField, Range(0f, 2f)] private float loadingLabelDelay = 0.4f;

    private CanvasGroup group;
    private GameObject loadingLabel;
    private bool loading;

    /// <summary>True from the start of the fade-out until the new scene has faded in.</summary>
    public static bool IsLoading => instance != null && instance.loading;

    /// <summary>
    /// Starts loading <paramref name="sceneName"/>. Ignored while another load is running, so repeated
    /// button presses can't stack loads. Returns false if the load was not started.
    /// </summary>
    public static bool Load(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("SceneLoader: no scene name given.");
            return false;
        }
        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError($"SceneLoader: scene '{sceneName}' is not in the Build Profiles scene list.");
            return false;
        }
        if (IsLoading) return false;

        EnsureInstance();
        instance.StartCoroutine(instance.LoadRoutine(sceneName));
        return true;
    }

    /// <summary>
    /// Puts time, audio and hitstop back to normal. Called before every load so no scene can start
    /// frozen, muted or in slow motion, whatever menu was open when it was left.
    /// </summary>
    public static void ResetGlobalState()
    {
        HitStop.Cancel();
        HitStop.Suspended = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    private IEnumerator LoadRoutine(string sceneName)
    {
        loading = true;
        group.blocksRaycasts = true; // the black overlay swallows clicks and taps during the transition
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); // no gamepad submits either

        yield return Fade(1f, fadeOutDuration);

        ResetGlobalState();
        float start = Time.unscaledTime;
        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
        while (op != null && !op.isDone)
        {
            loadingLabel.SetActive(Time.unscaledTime - start >= loadingLabelDelay);
            yield return null;
        }
        loadingLabel.SetActive(false);

        yield return null; // let the new scene run its first frame before it is revealed
        yield return Fade(0f, fadeInDuration);

        group.blocksRaycasts = false;
        loading = false;
    }

    private IEnumerator Fade(float target, float duration)
    {
        float from = group.alpha;
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, target, t / duration);
            yield return null;
        }
        group.alpha = target;
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;

        var root = new GameObject("[SceneLoader]");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<SceneLoader>();

        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000; // above every game canvas
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        root.AddComponent<GraphicRaycaster>();

        instance.group = root.AddComponent<CanvasGroup>();
        instance.group.alpha = 0f;
        instance.group.interactable = false;
        instance.group.blocksRaycasts = false;

        var black = new GameObject("Black", typeof(RectTransform));
        black.transform.SetParent(root.transform, false);
        Stretch((RectTransform)black.transform);
        black.AddComponent<Image>().color = Color.black;

        var label = new GameObject("Loading", typeof(RectTransform));
        label.transform.SetParent(root.transform, false);
        var rt = (RectTransform)label.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-60f, 50f);
        rt.sizeDelta = new Vector2(500f, 60f);
        var text = label.AddComponent<TextMeshProUGUI>();
        text.text = "Loading...";
        text.fontSize = 36f;
        text.alignment = TextAlignmentOptions.BottomRight;
        text.color = new Color(1f, 1f, 1f, 0.8f);
        text.raycastTarget = false;
        label.SetActive(false);
        instance.loadingLabel = label;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;
}
