using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Puts <see cref="GameSettings"/> into effect. Creates itself before the first scene loads and lives across scenes.
///   • Global, on start and on every change: frame rate, V-Sync, window, texture / anisotropic / LOD quality, and the
///     active URP asset (render scale, upscaling, MSAA, HDR, shadow distance / cascades / resolution).
///   • Per scene, on load and on every change: cameras (post-processing, FXAA / SMAA, draw distance, field of view),
///     the third-person camera (distance, shake), input (sensitivity, invert Y, touch controls, sprint hold / toggle per device, opacity),
///     terrain grass, soft / hard shadows per light, hit stop, and a global override volume (bloom, vignette, brightness).
///   • Audio: routes every AudioSource into the GameMixer groups (Story, Interface, Ambience, Effects) and sets the
///     group volumes.
/// In the Editor the URP asset and quality values it changes are put back when Play mode stops.
/// </summary>
[DefaultExecutionOrder(-300)]
public class SettingsApplier : MonoBehaviour
{
    private static SettingsApplier instance;

    // Option tables (indices are the values stored in SettingsData).
    private static readonly float[] LodBias = { 0.6f, 1f, 2f, 3f };
    private static readonly float[] FarScale = { 0.5f, 0.75f, 1f, 1.5f };
    private static readonly float[] GrassDensity = { 0.25f, 0.55f, 1f, 1f };
    private static readonly float[] GrassDistance = { 0.45f, 0.7f, 1f, 1.5f };
    private static readonly float[] CameraDistance = { 0.8f, 1f, 1.25f };
    // Shadows: off, low, medium, high, ultra → distance (m), cascades, resolution.
    private static readonly (float distance, int cascades, int resolution)[] ShadowLevels =
        { (0f, 1, 1024), (30f, 1, 1024), (50f, 1, 1024), (50f, 4, 2048), (90f, 4, 4096) };

    private AudioMixer mixer;
    private AudioMixerGroup effects, ambience, story, ui;
    private VolumeProfile overrideProfile;
    private ColorAdjustments colorOverride;
    private Bloom bloomOverride;
    private Vignette vignetteOverride;
    private readonly Dictionary<Camera, float> baseFar = new Dictionary<Camera, float>();
    private readonly Dictionary<Terrain, Vector2> baseGrass = new Dictionary<Terrain, Vector2>();
    private readonly Dictionary<Light, LightShadows> baseShadows = new Dictionary<Light, LightShadows>();
    private float baseExposure;
    private float nextRoute;
    private GameObject fpsRoot;
    private TextMeshProUGUI fpsText;
    private float fpsElapsed;
    private int fpsFrames;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("[Settings]");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<SettingsApplier>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    private void Awake()
    {
        mixer = Resources.Load<AudioMixer>("Audio/GameMixer");
        if (mixer != null)
        {
            effects = Group("Effects");
            ambience = Group("Ambience");
            story = Group("Story");
            ui = Group("Interface");
        }
        else Debug.LogWarning("SettingsApplier: Resources/Audio/GameMixer not found; only the master volume works.");

        overrideProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        colorOverride = overrideProfile.Add<ColorAdjustments>();
        bloomOverride = overrideProfile.Add<Bloom>();
        vignetteOverride = overrideProfile.Add<Vignette>();
        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1000f; // applied after every scene volume
        volume.sharedProfile = overrideProfile;

#if UNITY_EDITOR
        RememberEditorValues();
        Application.quitting += RestoreEditorValues;
#endif
        GameSettings.Changed += ApplyAll;
        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplyGlobal();
    }

    private void Start() => ApplyAudio(); // mixer parameters set before the first frame can be ignored

    private void OnDestroy()
    {
        GameSettings.Changed -= ApplyAll;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (overrideProfile != null) Destroy(overrideProfile);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        baseFar.Clear();
        baseGrass.Clear();
        baseShadows.Clear();
        baseExposure = SceneExposure();
        ApplyAll();
        RouteAudio();
    }

    private void ApplyAll()
    {
        ApplyGlobal();
        ApplyScene();
        ApplyAudio();
    }

    // ---------------------------------------------------------------- global

    private static void ApplyGlobal()
    {
        var d = GameSettings.Current;
        QualitySettings.vSyncCount = GameSettings.HasWindowSettings && d.vSync ? 1 : 0;
        Application.targetFrameRate = d.frameRate > 0 ? d.frameRate : (GameSettings.IsMobile ? 120 : -1);
        QualitySettings.globalTextureMipmapLimit = Mathf.Clamp(d.textures, 0, 2);
        QualitySettings.anisotropicFiltering = d.anisotropic == 0 ? AnisotropicFiltering.Disable : d.anisotropic == 1 ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;
        QualitySettings.lodBias = LodBias[Mathf.Clamp(d.detail, 0, LodBias.Length - 1)];
#if !UNITY_EDITOR
        if (GameSettings.HasWindowSettings) ApplyWindow(d);
#endif
        var urp = ActivePipeline();
        if (urp == null) return;
        urp.renderScale = Mathf.Clamp(d.renderScale, 0.5f, 2f);
        urp.upscalingFilter = d.upscaling == 1 ? UpscalingFilterSelection.FSR : UpscalingFilterSelection.Auto;
        urp.msaaSampleCount = d.antiAliasing == 3 ? 2 : d.antiAliasing == 4 ? 4 : 1;
        urp.supportsHDR = d.hdr;
        var s = ShadowLevels[Mathf.Clamp(d.shadows, 0, ShadowLevels.Length - 1)];
        urp.shadowDistance = s.distance;
        urp.shadowCascadeCount = s.cascades;
        urp.mainLightShadowmapResolution = GameSettings.IsMobile ? Mathf.Min(s.resolution, 2048) : s.resolution;
    }

    private static UniversalRenderPipelineAsset ActivePipeline() =>
        (QualitySettings.renderPipeline ?? GraphicsSettings.defaultRenderPipeline) as UniversalRenderPipelineAsset;

    private static void ApplyWindow(SettingsData d)
    {
        var mode = d.displayMode == 0 ? FullScreenMode.FullScreenWindow : d.displayMode == 1 ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.Windowed;
        int w = d.resolutionWidth, h = d.resolutionHeight;
        if (w <= 0 || h <= 0) { w = Screen.currentResolution.width; h = Screen.currentResolution.height; }
        if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode) Screen.SetResolution(w, h, mode);
    }

    // ---------------------------------------------------------------- scene

    private void ApplyScene()
    {
        var d = GameSettings.Current;
        HitStop.Enabled = d.hitStop;

        foreach (var cam in FindObjectsByType<Camera>(FindObjectsInactive.Include))
        {
            if (cam.targetTexture != null || cam.cameraType != CameraType.Game || cam.hideFlags != HideFlags.None) continue;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                data.renderPostProcessing = d.postProcessing;
                data.antialiasing = d.antiAliasing == 1 ? AntialiasingMode.FastApproximateAntialiasing
                                  : d.antiAliasing == 2 ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            }
            if (!baseFar.TryGetValue(cam, out float far)) baseFar[cam] = far = cam.farClipPlane;
            cam.farClipPlane = Mathf.Max(cam.nearClipPlane + 1f, far * FarScale[Mathf.Clamp(d.drawDistance, 0, FarScale.Length - 1)]);
            var rig = cam.GetComponent<ThirdPersonCamera>();
            if (rig != null)
            {
                cam.fieldOfView = Mathf.Clamp(d.fieldOfView, 40f, 100f);
                rig.DistanceScale = CameraDistance[Mathf.Clamp(d.cameraDistance, 0, CameraDistance.Length - 1)];
                rig.UserShakeScale = Mathf.Clamp01(d.cameraShake);
            }
            var bikeCamera = cam.GetComponent<BikeCamera>();
            if (bikeCamera != null) bikeCamera.ShakeScale = d.cameraShake;
        }

        foreach (var input in FindObjectsByType<PlayerInputHandler>())
        {
            input.MouseLookScale = d.mouseSensitivity;
            input.GamepadLookScale = d.gamepadSensitivity;
            input.TouchLookScale = d.touchSensitivity;
            input.InvertYSetting = d.invertY;
            input.ControlsMode = (PlayerInputHandler.MobileControlsMode)Mathf.Clamp(d.touchControls, 0, 2);
            input.KeyboardSprintToggle = d.keyboardSprint == 1;
            input.ControllerSprintToggle = d.controllerSprint == 1;
        }
        foreach (var mobile in FindObjectsByType<MobileInputUI>(FindObjectsInactive.Include))
        {
            mobile.Sprint = d.touchSprint == 1 ? MobileInputUI.SprintMode.Toggle : MobileInputUI.SprintMode.Hold;
            var group = mobile.GetComponent<CanvasGroup>();
            if (group == null) group = mobile.gameObject.AddComponent<CanvasGroup>();
            group.alpha = Mathf.Clamp(d.touchOpacity, 0.2f, 1f);
        }

        foreach (var t in FindObjectsByType<Terrain>())
        {
            if (!baseGrass.TryGetValue(t, out var g)) baseGrass[t] = g = new Vector2(t.detailObjectDensity, t.detailObjectDistance);
            int v = Mathf.Clamp(d.vegetation, 0, GrassDensity.Length - 1);
            t.detailObjectDensity = g.x * GrassDensity[v];
            t.detailObjectDistance = g.y * GrassDistance[v];
        }

        foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (!baseShadows.TryGetValue(l, out var original)) baseShadows[l] = original = l.shadows;
            l.shadows = original == LightShadows.Soft && !d.softShadows ? LightShadows.Hard : original;
        }

        // Bloom / vignette off and brightness: a global volume after every scene volume.
        bloomOverride.intensity.overrideState = !d.bloom;
        bloomOverride.intensity.value = 0f;
        vignetteOverride.intensity.overrideState = !d.vignette;
        vignetteOverride.intensity.value = 0f;
        colorOverride.postExposure.overrideState = Mathf.Abs(d.brightness) > 0.001f;
        colorOverride.postExposure.value = baseExposure + d.brightness;

        ShowFps(d.showFps);
    }

    /// <summary>The scene's own exposure (highest-priority global volume that sets one), so Brightness adds to it.</summary>
    private float SceneExposure()
    {
        float best = 0f, bestPriority = float.MinValue;
        foreach (var v in FindObjectsByType<Volume>())
        {
            if (!v.isGlobal || v.sharedProfile == null || v.sharedProfile == overrideProfile) continue;
            if (v.sharedProfile.TryGet(out ColorAdjustments c) && c.postExposure.overrideState && v.priority > bestPriority)
            {
                best = c.postExposure.value;
                bestPriority = v.priority;
            }
        }
        return best;
    }

    // ---------------------------------------------------------------- audio

    private AudioMixerGroup Group(string name)
    {
        var found = mixer.FindMatchingGroups(name);
        foreach (var g in found) if (g.name == name) return g;
        return found.Length > 0 ? found[0] : null;
    }

    private void ApplyAudio()
    {
        var d = GameSettings.Current;
        if (mixer == null) { AudioListener.volume = Mathf.Clamp01(d.masterVolume); return; }
        mixer.SetFloat("MasterVolume", ToDb(d.masterVolume));
        mixer.SetFloat("EffectsVolume", ToDb(d.effectsVolume));
        mixer.SetFloat("AmbienceVolume", ToDb(d.ambienceVolume));
        mixer.SetFloat("StoryVolume", ToDb(d.storyVolume));
        mixer.SetFloat("InterfaceVolume", ToDb(d.interfaceVolume));
        mixer.SetFloat("MusicVolume", ToDb(d.musicVolume));
    }

    private static float ToDb(float v) => v <= 0.0001f ? -80f : Mathf.Log10(Mathf.Clamp01(v)) * 20f;

    /// <summary>Sends every unrouted AudioSource to its mixer group (sources created later are picked up by the sweep).</summary>
    private void RouteAudio()
    {
        if (mixer == null) return;
        foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Include))
        {
            if (s.outputAudioMixerGroup != null) continue;
            if (s.GetComponentInParent<ComicPlayer>(true) != null) s.outputAudioMixerGroup = story;
            else if (s.GetComponentInParent<Canvas>(true) != null) s.outputAudioMixerGroup = ui;
            else if (s.loop) s.outputAudioMixerGroup = ambience;
            else s.outputAudioMixerGroup = effects;
        }
    }

    private void Update()
    {
        if (Time.unscaledTime >= nextRoute)
        {
            nextRoute = Time.unscaledTime + 0.5f;
            RouteAudio();
        }
        if (fpsRoot != null && fpsRoot.activeSelf)
        {
            fpsElapsed += Time.unscaledDeltaTime;
            fpsFrames++;
            if (fpsElapsed >= 0.5f)
            {
                fpsText.text = $"{fpsFrames / fpsElapsed:0} FPS  {1000f * fpsElapsed / fpsFrames:0.0} ms";
                fpsElapsed = 0f;
                fpsFrames = 0;
            }
        }
    }

    // ---------------------------------------------------------------- FPS counter

    private void ShowFps(bool show)
    {
        if (!show) { if (fpsRoot != null) fpsRoot.SetActive(false); return; }
        if (fpsRoot == null)
        {
            fpsRoot = new GameObject("FpsCounter", typeof(RectTransform));
            fpsRoot.transform.SetParent(transform, false);
            var canvas = fpsRoot.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1001;
            var scaler = fpsRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            var label = new GameObject("Label", typeof(RectTransform));
            label.transform.SetParent(fpsRoot.transform, false);
            var rt = (RectTransform)label.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-24f, -16f);
            rt.sizeDelta = new Vector2(400f, 40f);
            fpsText = label.AddComponent<TextMeshProUGUI>();
            fpsText.fontSize = 26f;
            fpsText.alignment = TextAlignmentOptions.TopRight;
            fpsText.color = new Color(0.6f, 1f, 0.7f, 0.9f);
            fpsText.raycastTarget = false;
            fpsText.text = "-- FPS";
        }
        fpsRoot.SetActive(true);
    }

#if UNITY_EDITOR
    // ---------------------------------------------------------------- Editor: leave the project as it was

    private UniversalRenderPipelineAsset editorAsset;
    private float eScale, eShadowDistance;
    private int eMsaa, eCascades, eShadowRes, eVsync, eMipLimit;
    private bool eHdr;
    private UpscalingFilterSelection eUpscaling;
    private float eLodBias;
    private AnisotropicFiltering eAniso;

    private void RememberEditorValues()
    {
        editorAsset = ActivePipeline();
        if (editorAsset != null)
        {
            eScale = editorAsset.renderScale; eMsaa = editorAsset.msaaSampleCount; eHdr = editorAsset.supportsHDR;
            eShadowDistance = editorAsset.shadowDistance; eCascades = editorAsset.shadowCascadeCount;
            eShadowRes = editorAsset.mainLightShadowmapResolution; eUpscaling = editorAsset.upscalingFilter;
        }
        eVsync = QualitySettings.vSyncCount; eMipLimit = QualitySettings.globalTextureMipmapLimit;
        eLodBias = QualitySettings.lodBias; eAniso = QualitySettings.anisotropicFiltering;
    }

    private void RestoreEditorValues()
    {
        Application.quitting -= RestoreEditorValues;
        if (editorAsset != null)
        {
            editorAsset.renderScale = eScale; editorAsset.msaaSampleCount = eMsaa; editorAsset.supportsHDR = eHdr;
            editorAsset.shadowDistance = eShadowDistance; editorAsset.shadowCascadeCount = eCascades;
            editorAsset.mainLightShadowmapResolution = eShadowRes; editorAsset.upscalingFilter = eUpscaling;
        }
        QualitySettings.vSyncCount = eVsync; QualitySettings.globalTextureMipmapLimit = eMipLimit;
        QualitySettings.lodBias = eLodBias; QualitySettings.anisotropicFiltering = eAniso;
        Application.targetFrameRate = -1;
    }
#endif
}
