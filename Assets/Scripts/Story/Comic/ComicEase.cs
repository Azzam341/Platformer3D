using UnityEngine;

/// <summary>Easing curves used by the comic cues (all take and return 0..1, some overshoot).</summary>
public enum ComicEaseType
{
    Linear, InQuad, OutQuad, InOutQuad, InCubic, OutCubic, InOutCubic, OutQuint,
    OutBack, OutBackStrong, OutElastic, OutBounce, SmoothStep
}

public static class ComicEase
{
    public static float Apply(ComicEaseType type, float t)
    {
        t = Mathf.Clamp01(t);
        switch (type)
        {
            case ComicEaseType.InQuad: return t * t;
            case ComicEaseType.OutQuad: return 1f - (1f - t) * (1f - t);
            case ComicEaseType.InOutQuad: return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
            case ComicEaseType.InCubic: return t * t * t;
            case ComicEaseType.OutCubic: return 1f - Mathf.Pow(1f - t, 3f);
            case ComicEaseType.InOutCubic: return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
            case ComicEaseType.OutQuint: return 1f - Mathf.Pow(1f - t, 5f);
            case ComicEaseType.OutBack: return Back(t, 1.70158f);
            case ComicEaseType.OutBackStrong: return Back(t, 2.6f);
            case ComicEaseType.OutElastic:
                return t <= 0f ? 0f : t >= 1f ? 1f : Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
            case ComicEaseType.OutBounce: return Bounce(t);
            case ComicEaseType.SmoothStep: return t * t * (3f - 2f * t);
            default: return t;
        }
    }

    private static float Back(float t, float c1)
    {
        float c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

    private static float Bounce(float t)
    {
        const float n1 = 7.5625f, d1 = 2.75f;
        if (t < 1f / d1) return n1 * t * t;
        if (t < 2f / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
        if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
        t -= 2.625f / d1;
        return n1 * t * t + 0.984375f;
    }

    /// <summary>Deterministic pseudo-random value in -1..1 for an integer seed (same result every frame and every run).</summary>
    public static float Hash(int seed)
    {
        unchecked
        {
            uint x = (uint)seed * 747796405u + 2891336453u;
            x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
            x = (x >> 22) ^ x;
            return x / (float)uint.MaxValue * 2f - 1f;
        }
    }
}
