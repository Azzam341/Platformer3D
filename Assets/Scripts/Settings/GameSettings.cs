using System;
using UnityEngine;

public enum QualityPreset { Low, Medium, High, Ultra, Custom }

/// <summary>Every player setting. Stored as JSON in PlayerPrefs (works on PC, Android and WebGL).</summary>
[Serializable]
public class SettingsData
{
    // ---- Graphics
    public int preset = (int)QualityPreset.High;
    public int resolutionWidth;          // 0 = the display's native resolution
    public int resolutionHeight;
    public int displayMode;              // 0 borderless full screen, 1 exclusive full screen, 2 windowed
    public bool vSync = true;
    public int frameRate = 60;           // 0 = unlimited
    public float renderScale = 1f;
    public int upscaling;                // 0 bilinear, 1 FSR 1.0
    public int antiAliasing = 2;         // 0 off, 1 FXAA, 2 SMAA, 3 MSAA 2x, 4 MSAA 4x
    public int shadows = 3;              // 0 off, 1 low, 2 medium, 3 high, 4 ultra
    public bool softShadows = true;
    public int textures;                 // 0 full, 1 half, 2 quarter
    public int anisotropic = 1;          // 0 off, 1 on, 2 forced
    public int detail = 2;               // level of detail: 0 low, 1 medium, 2 high, 3 ultra
    public int drawDistance = 2;         // 0 short, 1 medium, 2 long, 3 max
    public int vegetation = 2;           // 0 low, 1 medium, 2 high, 3 ultra
    public bool hdr = true;
    public bool postProcessing = true;
    public bool bloom = true;
    public bool vignette = true;
    public float brightness;             // exposure offset in EV, -1..1
    public bool showFps;

    // ---- Audio (0..1)
    public float masterVolume = 1f;
    public float effectsVolume = 1f;
    public float ambienceVolume = 1f;
    public float storyVolume = 1f;
    public float interfaceVolume = 1f;
    public float musicVolume = 0.8f;

    // ---- Controls
    public float mouseSensitivity = 1f;  // multipliers of the game's tuned defaults
    public float gamepadSensitivity = 1f;
    public float touchSensitivity = 1f;
    public bool invertY;
    public int touchControls;            // 0 auto, 1 on, 2 off
    public int keyboardSprint;           // 0 hold, 1 toggle
    public int controllerSprint = 1;     // 0 hold, 1 toggle
    public int touchSprint = 1;          // 0 hold, 1 toggle
    public float touchOpacity = 1f;

    // ---- Gameplay
    public float fieldOfView = 60f;
    public int cameraDistance = 1;       // 0 close, 1 normal, 2 far
    public float cameraShake = 1f;
    public bool hitStop = true;
    public bool tutorialHints = true;
    public int storyScenes;              // 0 play, 1 skip

    /// <summary>Which defaults this save has been brought up to (see <see cref="GameSettings.Load"/>). 0 = saved before revisions.</summary>
    public int revision;
}

/// <summary>
/// The player's settings: loaded once (lazily) from PlayerPrefs, changed by the settings menu, applied by
/// <see cref="SettingsApplier"/> (which listens to <see cref="Changed"/>), saved when the menu closes.
/// Defaults use the Medium preset on phones and High elsewhere, matching how the game looked before settings existed.
/// </summary>
public static class GameSettings
{
    private const string Key = "settings.v1";
    /// <summary>Revision 1 (2026-12-15): sprint defaults to toggle on touch and controllers.</summary>
    private const int Revision = 1;
    private static SettingsData current;

    /// <summary>Raised after any setting changed (live preview while the menu is open).</summary>
    public static event Action Changed;

    public static SettingsData Current
    {
        get { if (current == null) Load(); return current; }
    }

    public static bool IsMobile => Application.isMobilePlatform;
    public static bool IsWeb => Application.platform == RuntimePlatform.WebGLPlayer;
    /// <summary>Resolution, display mode and V-Sync are offered only where the player controls a window.</summary>
    public static bool HasWindowSettings => !IsMobile && !IsWeb;

    public static void Load()
    {
        string json = PlayerPrefs.GetString(Key, "");
        SettingsData loaded = null;
        if (!string.IsNullOrEmpty(json))
        {
            try { loaded = JsonUtility.FromJson<SettingsData>(json); }
            catch (Exception e) { Debug.LogWarning("GameSettings: saved settings unreadable, using defaults. " + e.Message); }
        }
        if (loaded != null) Upgrade(loaded);
        current = loaded ?? Defaults();
    }

    /// <summary>Brings an older save up to new defaults once; choices made after that are kept.</summary>
    private static void Upgrade(SettingsData d)
    {
        if (d.revision < 1)
        {
            // Saves from before revision 1 only stored the old touch default (hold): switch to toggle.
            d.touchSprint = 1;
            d.controllerSprint = 1;
            d.keyboardSprint = 0;
        }
        d.revision = Revision;
    }

    public static void Save()
    {
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(Current));
        PlayerPrefs.Save();
    }

    public static void NotifyChanged() => Changed?.Invoke();

    public static SettingsData Defaults()
    {
        var d = new SettingsData();
        d.revision = Revision;
        d.frameRate = IsMobile ? 60 : 0;
        d.vSync = !IsMobile;
        ApplyPreset(d, IsMobile ? QualityPreset.Medium : QualityPreset.High);
        return d;
    }

    public static void ResetToDefaults()
    {
        current = Defaults();
        NotifyChanged();
    }

    /// <summary>Sets every graphics option that a preset covers. Custom changes nothing.</summary>
    public static void ApplyPreset(SettingsData d, QualityPreset p)
    {
        d.preset = (int)p;
        switch (p)
        {
            case QualityPreset.Low:
                d.renderScale = IsMobile ? 0.6f : 0.75f; d.upscaling = 0; d.antiAliasing = 0; d.shadows = 0; d.softShadows = false;
                d.textures = 1; d.anisotropic = 0; d.detail = 0; d.drawDistance = 0; d.vegetation = 0;
                d.hdr = false; d.postProcessing = true; d.bloom = false; d.vignette = true;
                break;
            case QualityPreset.Medium:
                d.renderScale = IsMobile ? 0.8f : 0.9f; d.upscaling = 0; d.antiAliasing = 1; d.shadows = 2; d.softShadows = false;
                d.textures = 0; d.anisotropic = 1; d.detail = 1; d.drawDistance = 1; d.vegetation = 1;
                d.hdr = true; d.postProcessing = true; d.bloom = true; d.vignette = true;
                break;
            case QualityPreset.High:
                d.renderScale = IsMobile ? 0.9f : 1f; d.upscaling = 0; d.antiAliasing = 2; d.shadows = 3; d.softShadows = true;
                d.textures = 0; d.anisotropic = 1; d.detail = 2; d.drawDistance = 2; d.vegetation = 2;
                d.hdr = true; d.postProcessing = true; d.bloom = true; d.vignette = true;
                break;
            case QualityPreset.Ultra:
                d.renderScale = 1f; d.upscaling = 0; d.antiAliasing = 4; d.shadows = 4; d.softShadows = true;
                d.textures = 0; d.anisotropic = 2; d.detail = 3; d.drawDistance = 3; d.vegetation = 3;
                d.hdr = true; d.postProcessing = true; d.bloom = true; d.vignette = true;
                break;
        }
    }
}
