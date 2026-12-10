using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A comic-panel quad: the RectTransform's rectangle with each corner moved by an offset (slanted and diagonal panel
/// edges), optionally shrunk by an inset (frame lines are stacked shapes with growing insets) and clipped to a reveal
/// rectangle (wipe-in reveals). Used for panel frames, the stencil mask that cuts the art to the panel shape, caption
/// boxes and accent bars. Works with uGUI's <see cref="Mask"/>: the mask follows exactly this geometry.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class ComicShape : MaskableGraphic
{
    // Corner offsets in local pixels, y up: top-left, top-right, bottom-right, bottom-left.
    [SerializeField] private Vector2[] corners = new Vector2[4];
    [SerializeField, Min(0f)] private float inset;
    [Tooltip("Visible part of the shape, 0..1 of its rectangle (x right, y up). Animating it wipes the shape in.")]
    [SerializeField] private Rect reveal = new Rect(0f, 0f, 1f, 1f);

    private static readonly List<Vector2> polyA = new List<Vector2>(12);
    private static readonly List<Vector2> polyB = new List<Vector2>(12);

    /// <summary>Sets the four corner offsets (local pixels, y up: TL, TR, BR, BL) and the inset.</summary>
    public void SetShape(Vector2 tl, Vector2 tr, Vector2 br, Vector2 bl, float insetPixels)
    {
        if (corners == null || corners.Length != 4) corners = new Vector2[4];
        if (corners[0] == tl && corners[1] == tr && corners[2] == br && corners[3] == bl && Mathf.Approximately(inset, insetPixels)) return;
        corners[0] = tl; corners[1] = tr; corners[2] = br; corners[3] = bl;
        inset = insetPixels;
        SetVerticesDirty();
    }

    public Rect Reveal
    {
        get => reveal;
        set
        {
            if (reveal == value) return;
            reveal = value;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        if (r.width <= 0f || r.height <= 0f || reveal.width <= 0f || reveal.height <= 0f) return;
        if (corners == null || corners.Length != 4) corners = new Vector2[4];

        polyA.Clear();
        polyA.Add(new Vector2(r.xMin, r.yMax) + corners[0]);
        polyA.Add(new Vector2(r.xMax, r.yMax) + corners[1]);
        polyA.Add(new Vector2(r.xMax, r.yMin) + corners[2]);
        polyA.Add(new Vector2(r.xMin, r.yMin) + corners[3]);
        if (inset > 0f && !Inset(polyA, inset)) return;

        var clip = new Rect(r.x + reveal.x * r.width, r.y + reveal.y * r.height, reveal.width * r.width, reveal.height * r.height);
        ClipToRect(polyA, polyB, clip);
        if (polyB.Count < 3) return;

        Color32 c = color;
        for (int i = 0; i < polyB.Count; i++)
        {
            Vector2 p = polyB[i];
            vh.AddVert(p, c, new Vector2((p.x - r.x) / r.width, (p.y - r.y) / r.height));
        }
        for (int i = 1; i < polyB.Count - 1; i++) vh.AddTriangle(0, i, i + 1);
    }

    /// <summary>Moves every edge of a convex polygon inward by <paramref name="d"/> pixels. False if it collapses.</summary>
    private static bool Inset(List<Vector2> poly, float d)
    {
        int n = poly.Count;
        Vector2 centre = Vector2.zero;
        foreach (var p in poly) centre += p;
        centre /= n;
        var lineP = new Vector2[n];
        var lineD = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % n];
            Vector2 dir = (b - a).normalized;
            Vector2 normal = new Vector2(-dir.y, dir.x);
            if (Vector2.Dot(normal, centre - a) < 0f) normal = -normal; // point inward
            lineP[i] = a + normal * d;
            lineD[i] = dir;
        }
        for (int i = 0; i < n; i++)
        {
            int prev = (i + n - 1) % n;
            if (!Intersect(lineP[prev], lineD[prev], lineP[i], lineD[i], out Vector2 hit)) return false;
            poly[i] = hit;
        }
        // Collapsed (inset larger than the shape): the winding flips.
        float area = 0f;
        for (int i = 0; i < n; i++) { Vector2 a = poly[i], b = poly[(i + 1) % n]; area += a.x * b.y - b.x * a.y; }
        return area < 0f; // TL, TR, BR, BL in y-up space is clockwise (negative area)
    }

    private static bool Intersect(Vector2 p1, Vector2 d1, Vector2 p2, Vector2 d2, out Vector2 hit)
    {
        float cross = d1.x * d2.y - d1.y * d2.x;
        if (Mathf.Abs(cross) < 1e-6f) { hit = p2; return true; } // parallel edges: keep the point on the second line
        Vector2 w = p2 - p1;
        float t = (w.x * d2.y - w.y * d2.x) / cross;
        hit = p1 + d1 * t;
        return true;
    }

    /// <summary>Sutherland-Hodgman clip of a convex polygon against an axis-aligned rectangle.</summary>
    private static void ClipToRect(List<Vector2> input, List<Vector2> output, Rect clip)
    {
        output.Clear();
        output.AddRange(input);
        ClipEdge(output, 0, clip.xMin, true);
        ClipEdge(output, 0, clip.xMax, false);
        ClipEdge(output, 1, clip.yMin, true);
        ClipEdge(output, 1, clip.yMax, false);
    }

    private static readonly List<Vector2> scratch = new List<Vector2>(12);

    /// <summary>Keeps the part of the polygon on one side of the line axis = value (keepGreater: axis >= value).</summary>
    private static void ClipEdge(List<Vector2> poly, int axis, float value, bool keepGreater)
    {
        if (poly.Count == 0) return;
        scratch.Clear();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 cur = poly[i], prev = poly[(i + poly.Count - 1) % poly.Count];
            bool curIn = keepGreater ? cur[axis] >= value : cur[axis] <= value;
            bool prevIn = keepGreater ? prev[axis] >= value : prev[axis] <= value;
            if (curIn != prevIn)
            {
                float t = (value - prev[axis]) / (cur[axis] - prev[axis]);
                scratch.Add(prev + (cur - prev) * t);
            }
            if (curIn) scratch.Add(cur);
        }
        poly.Clear();
        poly.AddRange(scratch);
    }
}
