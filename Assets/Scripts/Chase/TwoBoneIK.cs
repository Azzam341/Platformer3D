using UnityEngine;

/// <summary>
/// Analytic two-bone IK (upper limb, lower limb, end): bends the chain so its end reaches <c>target</c>, with the middle
/// joint (elbow / knee) turned towards <c>poleDirection</c>. Out-of-reach targets are reached as far as the limb allows.
/// Works on any rig; used by <see cref="RiderRig"/> (hands on the grips, feet on the pegs) and by the comic studio.
/// </summary>
public static class TwoBoneIK
{
    public static void Solve(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 poleDirection)
    {
        if (upper == null || lower == null || end == null) return;
        Vector3 a = upper.position, b = lower.position, c = end.position;
        float lab = Vector3.Distance(a, b), lbc = Vector3.Distance(b, c);
        if (lab < 1e-4f || lbc < 1e-4f) return;
        float lat = Mathf.Clamp(Vector3.Distance(a, target), 0.01f, lab + lbc - 0.001f);

        float acAb0 = Angle(c - a, b - a);
        float baBc0 = Angle(a - b, c - b);
        float acAb1 = Mathf.Acos(Mathf.Clamp((lbc * lbc - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
        float baBc1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lbc * lbc) / (-2f * lab * lbc), -1f, 1f));

        // Bend in the chain's current plane (keeps the natural bend direction), then swing it onto the target.
        Vector3 axis = Vector3.Cross(c - a, b - a);
        if (axis.sqrMagnitude < 1e-8f) axis = Vector3.Cross(c - a, poleDirection);
        if (axis.sqrMagnitude < 1e-8f) return;
        axis.Normalize();
        upper.rotation = Quaternion.AngleAxis((acAb1 - acAb0) * Mathf.Rad2Deg, axis) * upper.rotation;
        lower.rotation = Quaternion.AngleAxis((baBc1 - baBc0) * Mathf.Rad2Deg, axis) * lower.rotation;
        upper.rotation = Quaternion.FromToRotation(end.position - a, target - a) * upper.rotation;

        // Twist the whole chain about the root-to-target line so the middle joint points at the pole.
        Vector3 line = target - a;
        if (line.sqrMagnitude < 1e-8f) return;
        line.Normalize();
        Vector3 mid = Vector3.ProjectOnPlane(lower.position - a, line);
        Vector3 pole = Vector3.ProjectOnPlane(poleDirection, line);
        if (mid.sqrMagnitude > 1e-8f && pole.sqrMagnitude > 1e-8f)
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(mid, pole, line), line) * upper.rotation;
    }

    private static float Angle(Vector3 u, Vector3 v) =>
        Mathf.Acos(Mathf.Clamp(Vector3.Dot(u.normalized, v.normalized), -1f, 1f));
}
