using System.Collections.Generic;
using UnityEngine;

/// <summary>What fills a track segment with hazards and enemies (the <see cref="ChaseDirector"/>).</summary>
public interface IChasePlanner
{
    /// <summary>Called when <paramref name="segment"/> is (re)built far ahead: decide its gap and spawn its hazards.</summary>
    void PlanSegment(ChaseTrack.Segment segment);
    /// <summary>Called before <paramref name="segment"/> is recycled: return its hazards to their pools.</summary>
    void ReleaseSegment(ChaseTrack.Segment segment);
}

/// <summary>
/// The endless forest road: a ring of <see cref="segmentCount"/> segments of <see cref="segmentLength"/> metres. The
/// one that falls <see cref="segmentsBehind"/> segments behind the bike is moved to the front and rebuilt: its ground
/// mesh is regenerated (flat dirt road, grass verges rising into hills; heights are a function of the absolute
/// distance, so neighbouring segments always meet seamlessly), and its own pooled trees, rocks and bushes are
/// re-scattered with a seed taken from the segment's index (no two segments look alike, nothing is instantiated after
/// the start). The planner then gives the segment its hazards. A segment can carry a ravine gap across the road.
///
/// The run ends at one great ravine across the whole landscape (<see cref="SetRavine"/>), jumped in <see cref="ChaseFinale"/>.
///
/// Ground for the bike is analytic (<see cref="GroundAt"/>): the road is flat at y 0 except over a gap.
/// </summary>
public class ChaseTrack : MonoBehaviour
{
    [Header("Road")]
    [SerializeField, Range(10f, 80f)] private float segmentLength = 30f;
    [SerializeField, Range(4, 24)] private int segmentCount = 12; // 10 ahead: 300 m of road at top speed
    [SerializeField, Range(1, 4)] private int segmentsBehind = 2;
    [Tooltip("Half the width of the dirt road (m).")]
    [SerializeField, Range(2f, 10f)] private float roadHalfWidth = 4.5f;
    [Tooltip("Flat grass shoulder either side of the road (m); the bike can ride on it.")]
    [SerializeField, Range(0f, 4f)] private float shoulder = 1.3f;
    [SerializeField, Range(10f, 80f)] private float groundHalfWidth = 48f;
    [SerializeField, Range(0.5f, 4f)] private float rowSpacing = 2f;

    [Header("Gaps")]
    [Tooltip("Depth of a ravine gap below the road.")]
    [SerializeField, Range(2f, 20f)] private float gapDepth = 9f;
    [Tooltip("How far either side of the road a ravine cuts into the verges.")]
    [SerializeField, Range(6f, 30f)] private float gapHalfWidth = 16f;

    [Header("Look")]
    [SerializeField] private Material roadMaterial;
    [SerializeField] private Material vergeMaterial;
    [SerializeField, Range(1f, 10f)] private float textureMetres = 3.2f;

    [Header("Scenery (pooled per segment)")]
    [SerializeField] private GameObject[] treePrefabs = new GameObject[0];
    [SerializeField] private GameObject[] rockPrefabs = new GameObject[0];
    [SerializeField] private GameObject[] bushPrefabs = new GameObject[0];
    [SerializeField, Range(0, 40)] private int treesPerSegment = 18;
    [SerializeField, Range(0, 20)] private int rocksPerSegment = 3;
    [SerializeField, Range(0, 40)] private int bushesPerSegment = 12;
    [SerializeField] private Vector2 treeScale = new Vector2(1.2f, 1.9f);
    [SerializeField] private Vector2 rockScale = new Vector2(0.8f, 2.4f);
    [SerializeField] private Vector2 bushScale = new Vector2(0.7f, 1.4f);

    public float SegmentLength => segmentLength;
    public float RoadHalfWidth => roadHalfWidth;
    /// <summary>Half width the bike may use (road plus shoulder).</summary>
    public float RideHalfWidth => roadHalfWidth + shoulder - 0.4f;
    public int SegmentsAhead => segmentCount - segmentsBehind;

    /// <summary>One piece of road.</summary>
    public class Segment
    {
        public int Index;
        public float AbsStart, AbsEnd;
        public Transform Root;
        public bool HasGap;
        public float GapStart, GapEnd;          // absolute z
        public readonly List<GameObject> Spawned = new List<GameObject>();
        internal MeshFilter Filter;
        internal Mesh Mesh;
        internal Transform[] Trees, Rocks, Bushes;
        internal BoxCollider GroundA, GroundB;
        public float LocalStart => ChaseWorld.Local(AbsStart);
    }

    private Segment[] segments;
    private IChasePlanner planner;
    private Vector3[] verts;
    private Vector3[] normals;
    private Vector2[] uvs;
    private int[] roadTris, vergeTris;
    private float[] columns;
    private int rows;
    private float ravineStart = float.PositiveInfinity, ravineEnd = float.PositiveInfinity, ravineDepth;
    /// <summary>The ravine keeps its full depth this far either side; beyond it the ground climbs back to the hills.</summary>
    private const float RavineHalfWidth = 33f;

    /// <summary>
    /// Cuts the ending's ravine (absolute metres) across the landscape. Call before <see cref="Build"/>. It may span
    /// several segments; both edges must lie on the ground rows (every <see cref="rowSpacing"/> metres).
    /// </summary>
    public void SetRavine(float startAbs, float endAbs, float depth)
    {
        ravineStart = startAbs;
        ravineEnd = endAbs;
        ravineDepth = depth;
    }

    private bool InRavine(float absZ, float margin = 0f) => absZ > ravineStart + 0.01f - margin && absZ < ravineEnd - 0.01f + margin;

    /// <summary>Height of the ground mesh along the ravine's rim: interpolated between its columns like the mesh itself.</summary>
    public float RimHeight(float x, float absZ)
    {
        if (columns == null) BuildColumns();
        for (int i = 0; i < columns.Length - 1; i++)
            if (x >= columns[i] && x <= columns[i + 1])
                return Mathf.Lerp(Height(columns[i], absZ, null), Height(columns[i + 1], absZ, null), Mathf.InverseLerp(columns[i], columns[i + 1], x));
        return Height(x, absZ, null);
    }

    /// <summary>
    /// Creates the segments around absolute distance <paramref name="startAbs"/> (0, or a checkpoint the run resumes
    /// from), called once by the director with the planner that fills them.
    /// </summary>
    public void Build(IChasePlanner chasePlanner, float startAbs = 0f)
    {
        planner = chasePlanner;
        int firstIndex = Mathf.FloorToInt(startAbs / segmentLength) - segmentsBehind;
        BuildColumns();
        segments = new Segment[segmentCount];
        for (int i = 0; i < segmentCount; i++)
        {
            var s = new Segment();
            var go = new GameObject("Segment");
            go.transform.SetParent(transform, false);
            s.Root = go.transform;
            s.Filter = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { roadMaterial, vergeMaterial };
            s.Mesh = new Mesh { name = "ChaseSegment" };
            s.Mesh.MarkDynamic();
            s.Filter.sharedMesh = s.Mesh;
            // Physical ground for the walkers (CharacterControllers); the bike uses the analytic GroundAt.
            s.GroundA = new GameObject("GroundA").AddComponent<BoxCollider>();
            s.GroundB = new GameObject("GroundB").AddComponent<BoxCollider>();
            s.GroundA.transform.SetParent(go.transform, false);
            s.GroundB.transform.SetParent(go.transform, false);
            s.Trees = Pool(go.transform, treePrefabs, treesPerSegment, "Trees");
            s.Rocks = Pool(go.transform, rockPrefabs, rocksPerSegment, "Rocks");
            s.Bushes = Pool(go.transform, bushPrefabs, bushesPerSegment, "Bushes");
            segments[i] = s;
            Rebuild(s, firstIndex + i);
        }
    }

    private Transform[] Pool(Transform parent, GameObject[] prefabs, int count, string name)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent, false);
        if (prefabs == null || prefabs.Length == 0 || count == 0) return new Transform[0];
        var list = new Transform[count];
        for (int i = 0; i < count; i++)
        {
            var p = prefabs[i % prefabs.Length];
            if (p == null) continue;
            list[i] = Instantiate(p, group).transform;
        }
        return list;
    }

    /// <summary>Recycles segments that fell behind <paramref name="bikeLocalZ"/>.</summary>
    public void Tick(float bikeLocalZ)
    {
        if (segments == null) return;
        float abs = ChaseWorld.Absolute(bikeLocalZ);
        for (int guard = 0; guard < segmentCount; guard++)
        {
            Segment oldest = segments[0];
            foreach (var s in segments) if (s.Index < oldest.Index) oldest = s;
            if (abs - oldest.AbsEnd < segmentLength * (segmentsBehind - 1) + 5f) break;
            int newest = int.MinValue;
            foreach (var s in segments) newest = Mathf.Max(newest, s.Index);
            planner?.ReleaseSegment(oldest);
            Rebuild(oldest, newest + 1);
        }
    }

    /// <summary>The segment that contains absolute distance <paramref name="absZ"/>, or null.</summary>
    public Segment SegmentAt(float absZ)
    {
        if (segments == null) return null;
        foreach (var s in segments) if (absZ >= s.AbsStart && absZ < s.AbsEnd) return s;
        return null;
    }

    /// <summary>
    /// Ground height under (x, local z): true with y = 0 on the road and its shoulders; false over a ravine gap.
    /// </summary>
    public bool GroundAt(float x, float localZ, out float y)
    {
        y = 0f;
        float abs = ChaseWorld.Absolute(localZ);
        var s = SegmentAt(abs);
        if (s != null && s.HasGap && abs > s.GapStart && abs < s.GapEnd && Mathf.Abs(x) < gapHalfWidth) return false;
        return true;
    }

    /// <summary>Height of the visible ground (road, shoulders and the hills of the verges) at (x, local z).</summary>
    public float SurfaceHeight(float x, float localZ)
    {
        float abs = ChaseWorld.Absolute(localZ);
        return Height(x, abs, SegmentAt(abs));
    }

    // ---------------------------------------------------------------- generation

    private void BuildColumns()
    {
        float r = roadHalfWidth, sh = roadHalfWidth + shoulder;
        var half = new List<float> { 0f, r * 0.34f, r * 0.67f, r, sh, sh + 1.7f, sh + 4.5f, sh + 9f, sh + 16f, sh + 26f, groundHalfWidth };
        var all = new List<float>();
        for (int i = half.Count - 1; i > 0; i--) all.Add(-half[i]);
        all.AddRange(half);
        columns = all.ToArray();
        rows = Mathf.Max(2, Mathf.RoundToInt(segmentLength / rowSpacing) + 1);
        int n = columns.Length * rows;
        verts = new Vector3[n];
        normals = new Vector3[n];
        uvs = new Vector2[n];
        var road = new List<int>();
        var verge = new List<int>();
        for (int j = 0; j < rows - 1; j++)
            for (int i = 0; i < columns.Length - 1; i++)
            {
                int a = j * columns.Length + i, b = a + 1, c = a + columns.Length, d = c + 1;
                bool isRoad = columns[i] >= -r - 0.01f && columns[i + 1] <= r + 0.01f;
                var list = isRoad ? road : verge;
                list.Add(a); list.Add(c); list.Add(b);
                list.Add(b); list.Add(c); list.Add(d);
            }
        roadTris = road.ToArray();
        vergeTris = verge.ToArray();
    }

    /// <summary>Ground height at (x, absolute z), with this segment's gap (if any).</summary>
    private float Height(float x, float absZ, Segment s)
    {
        float ax = Mathf.Abs(x);
        float flat = roadHalfWidth + shoulder;
        float h = 0f;
        if (ax > flat)
        {
            float t = ax - flat;
            float hills = (Mathf.PerlinNoise(absZ * 0.021f + (x > 0f ? 31.7f : 7.3f), ax * 0.045f) - 0.35f) * 7f;
            h = t * 0.16f + t * t * 0.0035f + hills * Mathf.Clamp01(t / 10f);
        }
        else if (ax > roadHalfWidth) h = 0.02f;
        if (s != null && s.HasGap && ax < gapHalfWidth + 3f)
        {
            float into = Mathf.Min(absZ - s.GapStart, s.GapEnd - absZ);       // > 0 inside the gap
            float edge = Mathf.Clamp01((into + 0.6f) / 1.2f);                    // steep lip
            float side = Mathf.Clamp01((gapHalfWidth + 3f - ax) / 3f);
            h = Mathf.Lerp(h, -gapDepth, edge * side);
        }
        return h;
    }

    private void Rebuild(Segment s, int index)
    {
        s.Index = index;
        s.AbsStart = index * segmentLength;
        s.AbsEnd = s.AbsStart + segmentLength;
        s.HasGap = false;
        s.Root.position = new Vector3(0f, 0f, ChaseWorld.Local(s.AbsStart));
        s.Root.name = $"Segment_{index:0000}";
        // The planner decides hazards and whether the road has a gap here.
        planner?.PlanSegment(s);
        GenerateMesh(s);
        Scatter(s);
        FitGround(s);
    }

    private void FitGround(Segment s)
    {
        float w = (roadHalfWidth + shoulder + 3f) * 2f;
        if (!s.HasGap)
        {
            SetBox(s.GroundA, 0f, segmentLength, w);
            s.GroundB.enabled = false;
            return;
        }
        SetBox(s.GroundA, 0f, s.GapStart - s.AbsStart, w);
        SetBox(s.GroundB, s.GapEnd - s.AbsStart, segmentLength, w);
    }

    private static void SetBox(BoxCollider box, float z0, float z1, float width)
    {
        box.enabled = z1 - z0 > 0.1f;
        box.center = new Vector3(0f, -0.5f, (z0 + z1) * 0.5f);
        box.size = new Vector3(width, 1f, Mathf.Max(0.1f, z1 - z0));
    }

    private void GenerateMesh(Segment s)
    {
        int cols = columns.Length;
        float tile = 1f / textureMetres;
        for (int j = 0; j < rows; j++)
        {
            float lz = j * (segmentLength / (rows - 1));
            float az = s.AbsStart + lz;
            for (int i = 0; i < cols; i++)
            {
                float x = columns[i];
                float h = InRavine(az) && Mathf.Abs(x) < RavineHalfWidth ? -ravineDepth : Height(x, az, s);
                int k = j * cols + i;
                verts[k] = new Vector3(x, h, lz);
                // Analytic normal from the height field (no seams between segments).
                float hx = Height(x + 0.5f, az, s) - Height(x - 0.5f, az, s);
                float hz = Height(x, az + 0.5f, s) - Height(x, az - 0.5f, s);
                normals[k] = new Vector3(-hx, 1f, -hz).normalized;
                uvs[k] = new Vector2(x * tile, Mathf.Repeat(az, 3200f) * tile);
            }
        }
        var m = s.Mesh;
        m.Clear();
        m.vertices = verts;
        m.normals = normals;
        m.uv = uvs;
        m.subMeshCount = 2;
        m.SetTriangles(roadTris, 0, false);
        m.SetTriangles(vergeTris, 1, false);
        m.RecalculateTangents();
        m.bounds = new Bounds(new Vector3(0f, 0f, segmentLength * 0.5f), new Vector3(groundHalfWidth * 2f, 60f, segmentLength + 2f));
    }

    /// <summary>How deep a scenery rock sits in the ground (m at scale 1).</summary>
    private const float RockSink = -0.35f;

    private void Scatter(Segment s)
    {
        var rng = new System.Random(s.Index * 7919 + 17);
        float Rnd() => (float)rng.NextDouble();
        float clear = roadHalfWidth + shoulder;
        // Trees: both sides, denser near the road (the forest walls the road in), never in a ravine.
        for (int i = 0; i < s.Trees.Length; i++)
            Place(s, s.Trees[i], Rnd, clear + 2.2f, clear + 30f, 0.55f, treeScale, true);
        for (int i = 0; i < s.Rocks.Length; i++)
        {
            Place(s, s.Rocks[i], Rnd, clear + 1.2f, clear + 14f, 1f, rockScale, true, RockSink);
            KeepOffRoad(s, s.Rocks[i], RideHalfWidth);
        }
        for (int i = 0; i < s.Bushes.Length; i++)
            Place(s, s.Bushes[i], Rnd, clear + 0.6f, clear + 9f, 1.6f, bushScale, false);
    }

    private void Place(Segment s, Transform t, System.Func<float> rnd, float minX, float maxX, float nearBias, Vector2 scale, bool randomYaw, float sink = 0f)
    {
        if (t == null) return;
        float side = rnd() < 0.5f ? -1f : 1f;
        float u = Mathf.Pow(rnd(), nearBias);                          // bias towards the road edge
        float x = side * Mathf.Lerp(minX, maxX, u);
        float lz = rnd() * segmentLength;
        float az = s.AbsStart + lz;
        if (InRavine(az, 2f) || s.HasGap && az > s.GapStart - 2f && az < s.GapEnd + 2f && Mathf.Abs(x) < gapHalfWidth + 2f)
        {
            t.gameObject.SetActive(false);
            return;
        }
        t.gameObject.SetActive(true);
        float k = Mathf.Lerp(scale.x, scale.y, rnd());
        t.localPosition = new Vector3(x, Height(x, az, s) + sink * k, lz);
        t.localRotation = Quaternion.Euler(0f, randomYaw ? rnd() * 360f : (side > 0 ? 180f : 0f) + (rnd() - 0.5f) * 60f, 0f);
        t.localScale = Vector3.one * k;
    }

    /// <summary>
    /// Moves a placed rock outwards when its size makes it reach inside <paramref name="edge"/>: the bike would ride through
    /// it. All other scatter stays where the seed puts it (the story comic's last panel shows the start of this road).
    /// </summary>
    private void KeepOffRoad(Segment s, Transform t, float edge)
    {
        if (t == null || !t.gameObject.activeSelf) return;
        var r = t.GetComponentInChildren<Renderer>();
        if (r == null) return;
        Vector3 p = t.localPosition;
        float side = Mathf.Sign(p.x);
        // A rock fills an ellipse of its box rather than the corners: that decides, the whole box then clears the edge.
        Bounds b = r.localBounds;
        float ax = r.transform.TransformVector(b.extents.x, 0f, 0f).x, az = r.transform.TransformVector(0f, 0f, b.extents.z).x;
        float middle = side * (r.transform.TransformPoint(b.center).x - s.Root.position.x);
        if (middle - new Vector2(ax, az).magnitude >= edge) return;
        p.x += side * (edge - middle + Mathf.Abs(ax) + Mathf.Abs(az));
        p.y = Height(p.x, s.AbsStart + p.z, s) + RockSink * t.localScale.x;
        t.localPosition = p;
    }

    private void OnEnable() => ChaseWorld.Shifted += OnShift;
    private void OnDisable() => ChaseWorld.Shifted -= OnShift;
    private void OnShift(float dz) { } // segment roots move with the scene; absolute distances are unchanged
}
