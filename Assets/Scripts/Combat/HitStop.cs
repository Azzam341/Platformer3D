using UnityEngine;

/// <summary>
/// Hitstop: briefly freezes (or heavily slows) game time when a hit lands so impacts read as heavy.
/// Call <see cref="Play"/> from anywhere; a hidden runner object is created on first use.
/// Overlapping requests extend the freeze instead of stacking, and the time scale that was active
/// before the first request is always restored. Runs on unscaled time, so it ends even at timeScale 0.
/// </summary>
public class HitStop : MonoBehaviour
{
    private static HitStop instance;

    private float restoreScale = 1f;
    private float endTime;      // Time.unscaledTime when the freeze ends
    private float activeScale;  // lowest scale requested by the overlapping requests
    private bool active;

    /// <summary>True while a hitstop is in progress.</summary>
    public static bool IsActive => instance != null && instance.active;

    /// <summary>
    /// While true (set by the pause menu) <see cref="Play"/> does nothing and a running hitstop never writes
    /// <see cref="Time.timeScale"/> when it ends, so a hitstop can neither un-freeze a pause nor leave
    /// the scale at 0 after resuming.
    /// </summary>
    public static bool Suspended;

    /// <summary>Freezes game time for <paramref name="duration"/> real-time seconds.</summary>
    /// <param name="timeScale">Time scale during the stop (0 = full freeze).</param>
    public static void Play(float duration, float timeScale = 0f)
    {
        if (duration <= 0f || Suspended) return;
        if (instance == null)
        {
            var go = new GameObject("[HitStop]") { hideFlags = HideFlags.HideAndDontSave };
            instance = go.AddComponent<HitStop>();
        }
        instance.Begin(duration, Mathf.Clamp01(timeScale));
    }

    /// <summary>Ends any running hitstop immediately and restores time.</summary>
    public static void Cancel()
    {
        if (instance != null) instance.End();
    }

    private void Begin(float duration, float scale)
    {
        if (!active)
        {
            restoreScale = Time.timeScale;
            activeScale = scale;
            active = true;
        }
        else activeScale = Mathf.Min(activeScale, scale);

        endTime = Mathf.Max(endTime, Time.unscaledTime + duration);
        Time.timeScale = activeScale;
    }

    private void Update()
    {
        if (active && Time.unscaledTime >= endTime) End();
    }

    private void End()
    {
        if (!active) return;
        active = false;
        if (Suspended) return; // paused: the pause menu owns the time scale
        // Only restore if nothing else (e.g. a pause menu) changed the scale meanwhile.
        if (Mathf.Approximately(Time.timeScale, activeScale)) Time.timeScale = restoreScale;
    }

    private void OnDisable() => End();

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

#if UNITY_EDITOR
    // Domain reload may be disabled: make sure a stale freeze never survives into the next Play session.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        Suspended = false;
    }
#endif
}
