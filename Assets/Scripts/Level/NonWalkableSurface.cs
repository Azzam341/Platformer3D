using UnityEngine;

/// <summary>
/// Marks the colliders on this object and its children as never-ground: the player slides off them instead of
/// standing on them, whatever their angle (see <see cref="PlayerController"/>). Used on the invisible boundary walls
/// and on the cliff rocks that line a level's path, so the edge of the level can't be climbed and the route stays
/// the path. Has no behaviour of its own.
/// </summary>
[DisallowMultipleComponent]
public class NonWalkableSurface : MonoBehaviour
{
    private static Collider lastCollider;
    private static bool lastResult;

    /// <summary>True if <paramref name="c"/> belongs to a NonWalkableSurface (cached for the last collider asked).</summary>
    public static bool Is(Collider c)
    {
        if (c == null) return false;
        if (c == lastCollider) return lastResult;
        lastCollider = c;
        lastResult = c.GetComponentInParent<NonWalkableSurface>() != null;
        return lastResult;
    }
}
