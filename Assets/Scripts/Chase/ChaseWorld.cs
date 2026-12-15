using System;
using UnityEngine;

/// <summary>
/// Shared state of the endless motorcycle chase.
///
/// Floating origin: the bike rides along +Z for ever, so every <see cref="ShiftDistance"/> metres the whole scene is
/// moved back by that much (<see cref="ShiftWorld"/>). <see cref="Offset"/> is the total shift, so an object's
/// absolute distance along the road is <c>transform.position.z + Offset</c>; terrain noise and the difficulty curve
/// use absolute distances, so nothing changes when the world moves.
/// </summary>
public static class ChaseWorld
{
    /// <summary>Total distance the world has been shifted back (metres).</summary>
    public static float Offset { get; private set; }

    /// <summary>The bike's local z beyond which the world is moved back.</summary>
    public const float ShiftDistance = 2000f;

    /// <summary>Raised after a shift, with the distance everything moved (negative z).</summary>
    public static event Action<float> Shifted;

    public static float Absolute(float localZ) => localZ + Offset;
    public static float Local(float absoluteZ) => absoluteZ - Offset;

    /// <summary>Moves every root object of the active scene by <paramref name="dz"/> along z (UI canvases excepted).</summary>
    public static void ShiftWorld(float dz)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.GetComponent<RectTransform>() != null) continue; // screen UI
            root.transform.position += new Vector3(0f, 0f, dz);
        }
        // Trails would draw a streak across the jump: clear them.
        foreach (var t in UnityEngine.Object.FindObjectsByType<TrailRenderer>(FindObjectsInactive.Exclude)) t.Clear();
        Physics.SyncTransforms();
        Offset -= dz;
        Shifted?.Invoke(dz);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Offset = 0f; Shifted = null; }

    /// <summary>Resets the shift when a chase scene starts (scene objects begin at their authored positions).</summary>
    public static void ResetOffset() => Offset = 0f;

    /// <summary>
    /// Starts the road further along (a run resumed from a checkpoint): local z <paramref name="localZ"/> becomes
    /// absolute distance <paramref name="absoluteZ"/>. Call before the track is built.
    /// </summary>
    public static void StartAt(float absoluteZ, float localZ) => Offset = absoluteZ - localZ;
}
