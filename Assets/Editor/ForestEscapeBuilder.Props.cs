using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ForestEscape props built from high-quality materials: CC0 Poly Haven textures (rock face, mossy rock, weathered
/// planks, pine bark, terrain layers, sky HDRI), Jermesa Studio rocks/trees/mountains, and generated textures
/// (grass cards, water normals, rope, chain-link, log end grain, waterfall streaks; Docs/tools/make_forest_textures.py).
/// </summary>
public static partial class ForestEscapeBuilder
{
    private const string SkyHdri = "kloofendal_48d_partly_cloudy_puresky";
    private const string SkyMaterialPathHD = Folder + "/ForestSky.mat";
    private const string WaterMaterialPathHD = Folder + "/RiverWater.mat";

    private static Material rockFaceMat, mossyRockMat, planksMat, barkMat, logEndMat, ropeMat, metalMat, chainMat, riverWaterMat, waterfallMat, leavesMat;
    private static readonly List<Vector3> placedRocks = new List<Vector3>();
    private static UnityEngine.Mesh[] bushMeshes;

    // =================================================================================================
    // Materials
    // =================================================================================================

    private static void EnsureHDAssets()
    {
        EnsureFolder(Folder, "Terrain");
        EnsureTextureImports();
        rockFaceMat = LitMaterial("RockFace", "rock_face_03", 0.7f);
        mossyRockMat = LitMaterial("MossyRock", "mossy_rock", 0.6f);
        planksMat = LitMaterial("BridgePlanks", "weathered_planks", 0.6f);
        barkMat = LitMaterial("LogBark", "pine_bark", 0.5f);
        logEndMat = MaterialAsset(Folder + "/LogEnd.mat", "Universal Render Pipeline/Lit", m =>
        {
            m.SetTexture("_BaseMap", Generated("LogEndGrain.png"));
            m.SetFloat("_Smoothness", 0.15f);
        });
        ropeMat = MaterialAsset(Folder + "/Rope.mat", "Universal Render Pipeline/Lit", m =>
        {
            m.SetTexture("_BaseMap", Generated("Rope.png"));
            m.SetFloat("_Smoothness", 0.1f);
        });
        metalMat = MaterialAsset(Folder + "/FenceMetal.mat", "Universal Render Pipeline/Lit", m =>
        {
            m.SetColor("_BaseColor", new Color(0.55f, 0.57f, 0.58f));
            m.SetFloat("_Metallic", 0.8f);
            m.SetFloat("_Smoothness", 0.45f);
        });
        chainMat = MaterialAsset(Folder + "/ChainLink.mat", "Universal Render Pipeline/Lit", m =>
        {
            m.SetTexture("_BaseMap", Generated("ChainLink.png"));
            m.SetTextureScale("_BaseMap", new Vector2(1f, 1f));
            m.SetFloat("_Metallic", 0.7f);
            m.SetFloat("_Smoothness", 0.4f);
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.4f);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
        });
        // River water: the Polytope water shader with natural colours and a generated HD normal map.
        var pt = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPath);
        riverWaterMat = AssetDatabase.LoadAssetAtPath<Material>(WaterMaterialPathHD);
        if (riverWaterMat == null)
        {
            riverWaterMat = new Material(pt) { name = "RiverWater" };
            AssetDatabase.CreateAsset(riverWaterMat, WaterMaterialPathHD);
        }
        riverWaterMat.shader = pt.shader;
        riverWaterMat.SetColor("_DeepColor", new Color(0.04f, 0.14f, 0.14f, 0.96f));
        riverWaterMat.SetColor("_ShallowColor", new Color(0.20f, 0.34f, 0.28f, 0.7f));
        riverWaterMat.SetFloat("_Depth", 0.9f);
        riverWaterMat.SetFloat("_DepthStrength", 0.85f);
        riverWaterMat.SetFloat("_Smootness", 0.7f);
        riverWaterMat.SetFloat("_Mettalic", 0.05f);
        riverWaterMat.SetTexture("_NormalMapTexture", Generated("WaterNormal.png"));
        riverWaterMat.SetFloat("_NormalMapWavesSpeed", 0.12f);
        riverWaterMat.SetFloat("_NormalMapsWavesSize", 3.5f);
        riverWaterMat.SetColor("_FoamColor", new Color(0.85f, 0.92f, 0.9f, 0.6f));
        riverWaterMat.SetFloat("_FoamAmount", 0.22f);
        EditorUtility.SetDirty(riverWaterMat);
        waterfallMat = MaterialAsset(Folder + "/Waterfall.mat", "Universal Render Pipeline/Unlit", m =>
        {
            m.SetTexture("_BaseMap", Generated("WaterfallStreaks.png"));
            m.SetTextureScale("_BaseMap", new Vector2(2f, 1.5f));
            m.SetColor("_BaseColor", new Color(0.86f, 0.93f, 0.96f, 0.9f));
            MakeTransparent(m);
            m.SetFloat("_Cull", 0f);
        });
        EnsureForestTree();
        leavesMat = AssetDatabase.LoadAssetAtPath<Material>(LeavesMaterialPath);
        bushMeshes = new[] { BushMesh(301), BushMesh(302), BushMesh(303) };
        report.AppendLine("  HD materials (Assets/Level/Forest): RockFace / MossyRock / BridgePlanks / LogBark (URP Lit with CC0 Poly Haven rock_face_03, mossy_rock, weathered_planks, pine_bark: " +
                          "2K colour + normal + mask maps for metallic/smoothness/occlusion), LogEnd, Rope, FenceMetal, ChainLink (alpha-clipped, both sides), RiverWater (Polytope water shader, " +
                          "natural deep/shallow colours, generated 1K normal map), Waterfall (URP Unlit transparent streaks); leaf-card bush meshes x3 (ForestTreeLeaves)");
    }

    private static Material LitMaterial(string name, string slug, float smoothness)
    {
        return MaterialAsset($"{Folder}/{name}.mat", "Universal Render Pipeline/Lit", m =>
        {
            m.SetTexture("_BaseMap", Tex(slug, "diffuse"));
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", Tex(slug, "nor_gl"));
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            var mask = Tex(slug, "mask");
            m.SetTexture("_MetallicGlossMap", mask);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_OcclusionMap", mask);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
            m.enableInstancing = true;
        });
    }

    // =================================================================================================
    // Logs (rafts, fallen trees): bark cylinder with end-grain caps
    // =================================================================================================

    private static readonly Dictionary<string, UnityEngine.Mesh> logMeshes = new Dictionary<string, UnityEngine.Mesh>();

    private static UnityEngine.Mesh LogMesh(float length, float radius, int seed)
    {
        string key = $"{length:F2}_{radius:F2}_{seed}";
        if (logMeshes.TryGetValue(key, out var cached)) return cached;
        var r = new System.Random(seed);
        const int sides = 14, rings = 6;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var bark = new List<int>(); var caps = new List<int>();
        float bend = (float)(r.NextDouble() - 0.5) * 0.08f;
        for (int k = 0; k <= rings; k++)
        {
            float t = k / (float)rings;
            float z = (t - 0.5f) * length;
            float rad = radius * Mathf.Lerp(1.05f, 0.88f, t) * (1f + (float)(r.NextDouble() - 0.5) * 0.05f);
            float yOff = Mathf.Sin(t * Mathf.PI) * bend * length;
            for (int s = 0; s <= sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                v.Add(dir * rad + new Vector3(0f, yOff, z));
                n.Add(dir);
                uv.Add(new Vector2(s / (float)sides * Mathf.PI * 2f * radius / 1.2f, z / 1.2f));
            }
        }
        for (int k = 0; k < rings; k++)
            for (int s = 0; s < sides; s++)
            {
                int i0 = k * (sides + 1) + s, i1 = i0 + 1, i2 = i0 + sides + 1, i3 = i2 + 1;
                bark.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
            }
        foreach (int end in new[] { 0, rings })
        {
            int centre = v.Count;
            float z = (end / (float)rings - 0.5f) * length;
            var ringStart = end * (sides + 1);
            Vector3 normal = end == 0 ? Vector3.back : Vector3.forward;
            Vector3 c = Vector3.zero;
            for (int s = 0; s < sides; s++) c += v[ringStart + s];
            c /= sides;
            v.Add(c); n.Add(normal); uv.Add(new Vector2(0.5f, 0.5f));
            for (int s = 0; s <= sides; s++)
            {
                Vector3 p = v[ringStart + s];
                v.Add(p); n.Add(normal);
                float a = s / (float)sides * Mathf.PI * 2f;
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * 0.48f, 0.5f + Mathf.Sin(a) * 0.48f));
            }
            for (int s = 0; s < sides; s++)
            {
                if (end == 0) caps.AddRange(new[] { centre, centre + 1 + s, centre + 2 + s });
                else caps.AddRange(new[] { centre, centre + 2 + s, centre + 1 + s });
            }
        }
        var mesh = new UnityEngine.Mesh { name = $"Log_{key}" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(bark, 0);
        mesh.SetTriangles(caps, 1);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        generatedMeshes.Add(mesh);
        logMeshes[key] = mesh;
        return mesh;
    }

    /// <summary>A log lying along local +z, its bottom on <paramref name="groundCentre"/>.</summary>
    private static GameObject Log(Transform parent, string name, Vector3 groundCentre, float yaw, float length, float radius, int seed, bool collider)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(groundCentre + Vector3.up * radius * 0.92f, Quaternion.Euler(0f, yaw, 0f));
        go.AddComponent<MeshFilter>().sharedMesh = LogMesh(length, radius, seed);
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { barkMat, logEndMat };
        if (collider)
        {
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            cap.radius = radius;
            cap.height = length;
        }
        Count("Log (bark)");
        return go;
    }

    // =================================================================================================
    // Plank bridge: flat deck of weathered planks on two stringers, posts and rope rails
    // =================================================================================================

    private static void PlankBridge(Transform parent, string name, float x, float zStart, float zEnd, float deckY, (float from, float to)[] gaps)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.position = new Vector3(x, deckY, 0f);
        var r = new System.Random(name.GetHashCode());
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var wood = new List<int>(); var rope = new List<int>();
        bool InGap(float z) { foreach (var g in gaps) if (z > g.from && z < g.to) return true; return false; }
        const float plankW = 0.24f, pitch = 0.27f, deckHalf = 0.9f, thick = 0.07f;
        int planks = 0;
        for (float z = zStart + pitch * 0.5f; z < zEnd; z += pitch)
        {
            if (InGap(z)) continue;
            float jx = (float)(r.NextDouble() - 0.5) * 0.06f, yaw = (float)(r.NextDouble() - 0.5) * 3f, dy = (float)(r.NextDouble() - 0.5) * 0.012f;
            int column = r.Next(6);
            float v0 = (float)r.NextDouble() * 0.5f;
            var rot = Quaternion.Euler(0f, yaw, (float)(r.NextDouble() - 0.5) * 1.5f);
            AddBox(v, n, uv, wood, new Vector3(jx, -thick * 0.5f + dy, z), rot, new Vector3(deckHalf * 2f + (float)(r.NextDouble() - 0.5) * 0.1f, thick, plankW),
                   new Rect(column / 6f, v0, 1f / 6f, 0.5f));
            planks++;
        }
        // Two dangling broken planks at every gap.
        foreach (var g in gaps)
            foreach (float z in new[] { g.from + 0.15f, g.to - 0.15f })
                AddBox(v, n, uv, wood, new Vector3((float)(r.NextDouble() - 0.5) * 0.6f, -0.55f, z), Quaternion.Euler(70f + (float)r.NextDouble() * 15f, 0f, (float)(r.NextDouble() - 0.5) * 20f),
                       new Vector3(0.9f, thick, plankW), new Rect(0.5f, 0.2f, 1f / 6f, 0.25f));
        // Stringers (broken at the gaps), posts every 2.4 m, rope rails at 0.55 and 1.05 m (continuous across gaps).
        var spans = new List<(float a, float b)>();
        float s0 = zStart;
        foreach (var g in gaps) { spans.Add((s0, g.from)); s0 = g.to; }
        spans.Add((s0, zEnd));
        foreach (var span in spans)
        {
            foreach (float sx in new[] { -0.72f, 0.72f })
                AddBox(v, n, uv, wood, new Vector3(sx, -thick - 0.1f, (span.a + span.b) * 0.5f), Quaternion.identity, new Vector3(0.14f, 0.2f, span.b - span.a), new Rect(0f, 0f, 1f / 6f, 1f));
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -0.05f, (span.a + span.b) * 0.5f);
            box.size = new Vector3(deckHalf * 2f, 0.1f, span.b - span.a);
        }
        var posts = new List<float>();
        for (float z = zStart + 0.1f; z <= zEnd - 0.05f; z += 2.4f) if (!InGap(z)) posts.Add(z);
        if (!InGap(zEnd - 0.1f)) posts.Add(zEnd - 0.1f);
        foreach (float z in posts)
            foreach (float sx in new[] { -0.98f, 0.98f })
                AddBox(v, n, uv, wood, new Vector3(sx, 0.45f, z), Quaternion.Euler(0f, 0f, sx * 2f), new Vector3(0.11f, 1.15f, 0.11f), new Rect(0.2f, 0.1f, 0.05f, 0.4f));
        foreach (float sx in new[] { -0.98f, 0.98f })
            foreach (float h in new[] { 0.55f, 1.0f })
                for (int p = 0; p < posts.Count - 1; p++)
                    AddRope(v, n, uv, rope, new Vector3(sx, h, posts[p]), new Vector3(sx, h, posts[p + 1]), 0.025f, 0.08f);
        foreach (float sx in new[] { -0.98f, 0.98f })
        {
            var rail = root.AddComponent<BoxCollider>();
            rail.center = new Vector3(sx, 0.6f, (zStart + zEnd) * 0.5f);
            rail.size = new Vector3(0.12f, 1.2f, zEnd - zStart);
        }
        var mesh = new UnityEngine.Mesh { name = "Bridge_" + name, indexFormat = IndexFormat.UInt32 };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 2;
        mesh.SetTriangles(wood, 0);
        mesh.SetTriangles(rope, 1);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        generatedMeshes.Add(mesh);
        root.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.AddComponent<MeshRenderer>().sharedMaterials = new[] { planksMat, ropeMat };
        Count("PlankBridge");
        report.AppendLine($"  {name}: plank bridge x {x}, deck top y {deckY} (flat), z {zStart:F1}..{zEnd:F1}, gaps [{string.Join(", ", System.Array.ConvertAll(gaps, g => $"{g.from:F1}..{g.to:F1}"))}]; {planks} weathered planks (1.8 m wide, small random twist), " +
                          "stringers, posts every 2.4 m, rope rails at 0.55 / 1.0 m; BoxColliders: deck per span (top = deck) and a 1.2 m rail on each side");
    }

    private static void AddBox(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 c, Quaternion rot, Vector3 size, Rect uvRect)
    {
        Vector3 h = size * 0.5f;
        var faces = new (Vector3 normal, Vector3 u, Vector3 w)[]
        {
            (Vector3.up, Vector3.right, Vector3.forward), (Vector3.down, Vector3.right, Vector3.back),
            (Vector3.forward, Vector3.left, Vector3.up), (Vector3.back, Vector3.right, Vector3.up),
            (Vector3.right, Vector3.forward, Vector3.up), (Vector3.left, Vector3.back, Vector3.up),
        };
        foreach (var f in faces)
        {
            Vector3 nc = Vector3.Scale(f.normal, h);
            Vector3 du = Vector3.Scale(f.u, h), dw = Vector3.Scale(f.w, h);
            int k = v.Count;
            Vector3[] corners = { nc - du - dw, nc + du - dw, nc + du + dw, nc - du + dw };
            for (int i = 0; i < 4; i++)
            {
                v.Add(c + rot * corners[i]);
                n.Add(rot * f.normal);
            }
            // planks: the wood grain runs along the plank's length (x); end faces get a thin slice
            uv.Add(new Vector2(uvRect.xMin, uvRect.yMin)); uv.Add(new Vector2(uvRect.xMax, uvRect.yMin));
            uv.Add(new Vector2(uvRect.xMax, uvRect.yMax)); uv.Add(new Vector2(uvRect.xMin, uvRect.yMax));
            t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
    }

    private static void AddRope(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, Vector3 a, Vector3 b, float radius, float sag)
    {
        const int seg = 8, sides = 6;
        int start = v.Count;
        Vector3 axis = (b - a).normalized;
        Vector3 side = Vector3.Cross(axis, Vector3.up).normalized;
        float len = Vector3.Distance(a, b);
        for (int i = 0; i <= seg; i++)
        {
            float tt = i / (float)seg;
            Vector3 c = Vector3.Lerp(a, b, tt) + Vector3.down * (Mathf.Sin(tt * Mathf.PI) * sag);
            for (int s = 0; s <= sides; s++)
            {
                float ang = s / (float)sides * Mathf.PI * 2f;
                Vector3 dir = Mathf.Cos(ang) * side + Mathf.Sin(ang) * Vector3.up;
                v.Add(c + dir * radius); n.Add(dir);
                uv.Add(new Vector2(tt * len / 0.25f, s / (float)sides));
            }
        }
        for (int i = 0; i < seg; i++)
            for (int s = 0; s < sides; s++)
            {
                int i0 = start + i * (sides + 1) + s, i1 = i0 + 1, i2 = i0 + sides + 1, i3 = i2 + 1;
                t.AddRange(new[] { i0, i1, i2, i1, i3, i2 });
            }
    }

    // =================================================================================================
    // Leaf-card bushes (the Jermesa beech leaves on crossed cards)
    // =================================================================================================

    private static UnityEngine.Mesh BushMesh(int seed)
    {
        var r = new System.Random(seed);
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        int cards = 26;
        for (int c = 0; c < cards; c++)
        {
            float yaw = (float)r.NextDouble() * 360f, pitch = (float)(r.NextDouble() - 0.5) * 50f;
            float size = 0.9f + (float)r.NextDouble() * 0.6f;
            Vector3 centre = new Vector3((float)(r.NextDouble() - 0.5) * 1.3f, 0.35f + (float)r.NextDouble() * 0.75f, (float)(r.NextDouble() - 0.5) * 1.3f);
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 right = rot * Vector3.right * size * 0.5f, up = rot * Vector3.up * size * 0.5f;
            int k = v.Count;
            Vector3[] corners = { centre - right - up, centre + right - up, centre + right + up, centre - right + up };
            foreach (var p in corners)
            {
                v.Add(p);
                n.Add((p - new Vector3(0f, 0.2f, 0f)).normalized); // outward from the bush: soft, rounded lighting
            }
            uv.Add(new Vector2(0f, 0f)); uv.Add(new Vector2(1f, 0f)); uv.Add(new Vector2(1f, 1f)); uv.Add(new Vector2(0f, 1f));
            t.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }
        var mesh = new UnityEngine.Mesh { name = $"Bush_{seed}" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        generatedMeshes.Add(mesh);
        return mesh;
    }

    private static GameObject Bush(Transform parent, Vector3 ground, float yaw, float scale, int variant)
    {
        var go = new GameObject("Bush");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(ground - Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f));
        go.transform.localScale = new Vector3(scale, scale * (0.8f + 0.3f * (variant % 2)), scale);
        go.AddComponent<MeshFilter>().sharedMesh = bushMeshes[variant % bushMeshes.Length];
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = leavesMat;
        Count("Bush (leaf cards)");
        return go;
    }

    // =================================================================================================
    // Chain-link perimeter fence at the lab
    // =================================================================================================

    private static void ChainLinkFence(Transform parent)
    {
        var fence = Group("PerimeterFence", parent);
        float z = 5.5f;
        float[] postsX = { -10.6f, -8.4f, -6.2f, -4.0f, 4.0f, 6.2f, 8.4f, 10.6f };
        foreach (float px in postsX)
        {
            var post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "FencePost";
            post.transform.SetParent(fence, false);
            Vector3 g = OnGround(new Vector3(px, 0f, z));
            post.transform.position = g + Vector3.up * 1.1f;
            post.transform.localScale = new Vector3(0.07f, 1.1f, 0.07f);
            post.GetComponent<MeshRenderer>().sharedMaterial = metalMat;
        }
        for (int i = 0; i < postsX.Length - 1; i++)
        {
            float a = postsX[i], b = postsX[i + 1];
            bool knocked = a == -4.0f; // the opening the robot crashed through: its panels lie flat
            if (knocked)
            {
                foreach (var (cx, yaw, roll) in new[] { (-2.2f, 8f, 84f), (2.0f, -12f, -80f) })
                    FencePanel(fence, "FencePanel_Flattened", OnGround(new Vector3(cx, 0f, z + 1.1f)) + Vector3.up * 0.06f, Quaternion.Euler(roll, yaw, 0f), 2.1f, false);
                continue;
            }
            Vector3 c = OnGround(new Vector3((a + b) * 0.5f, 0f, z)) + Vector3.up * 1.05f;
            FencePanel(fence, "FencePanel", c, Quaternion.identity, b - a, true);
        }
        report.AppendLine("  S00_LabExit/PerimeterFence: chain-link lab fence at z 5.5 (FenceMetal posts every 2.2 m at x ±4..±10.6, ChainLink panels 2.1 m tall with thin BoxColliders); " +
                          "the 8 m opening the robot crashed through has its two panels lying flat on the path");
    }

    private static void FencePanel(Transform parent, string name, Vector3 centre, Quaternion rot, float width, bool collider)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.transform.SetParent(parent, false);
        q.transform.SetPositionAndRotation(centre, rot);
        q.transform.localScale = new Vector3(width, 2.1f, 1f);
        var mr = q.GetComponent<MeshRenderer>();
        mr.sharedMaterial = chainMat;
        var block = new MaterialPropertyBlock();
        block.SetVector("_BaseMap_ST", new Vector4(width / 1.2f, 2.1f / 1.2f, 0f, 0f));
        mr.SetPropertyBlock(block);
        if (collider)
        {
            var box = q.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.05f);
        }
    }

    // =================================================================================================
    // Cliffs from the Jermesa rocks: corridor edges, gorge and ravine walls, river banks
    // =================================================================================================

    private static bool RockySection(float z) =>
        z < 12f || (z > 224f && z < 274f) || (z > 300f && z < 340f) || (z > 362f && z < 470f) || z > 500f;

    private static void BuildRockCliffs(Transform parent)
    {
        placedRocks.Clear();
        var edge = Group("CorridorCliffs", parent);
        var walls = Group("ChannelWalls", parent);
        var banks = Group("RiverBanks", parent);
        string[] tall = { MT + "rock_set_02", MT + "rock_set_02", MT + "rock_set_01", MT + "rock_set_04" };
        var rr = new System.Random(77);
        float Rnd() => (float)rr.NextDouble();
        int edgeCount = 0, wallCount = 0, bankCount = 0;

        // (a) corridor edges: on the boundary line, facing the path.
        for (int s = 0; s < path.Length - 1; s++)
        {
            var a = path[s];
            var b = path[s + 1];
            Vector2 dir = new Vector2(b.x - a.x, b.z - a.z);
            float len = dir.magnitude;
            if (len < 0.5f) continue;
            dir /= len;
            Vector2 normal = new Vector2(-dir.y, dir.x);
            for (float d = 0f; d < len; d += 4.2f)
            {
                float t = d / len;
                float w = Mathf.Lerp(a.w, b.w, t);
                Vector2 c = new Vector2(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.z, b.z, t));
                foreach (float side in new[] { -1f, 1f })
                {
                    bool rocky = RockySection(c.y);
                    if (!rocky && Rnd() > 0.45f) continue;
                    float off = w + BoundaryOffset + 0.3f + Rnd() * 0.9f;
                    Vector2 p = c + normal * side * off + dir * (Rnd() - 0.5f) * 2f;
                    Corridor(p.x, p.y, out _, out float e, out _, out _);
                    if (e < BoundaryOffset - 0.2f) continue;               // inside another stretch of the path (a bend)
                    if (NearChannel(p.x, p.y, 2f) || Excluded(p.x, p.y)) continue;
                    if (!TryGround(p.x, p.y, out Vector3 g, out _)) continue;
                    float scale = rocky ? 2.6f + Rnd() * 1.8f : 1.6f + Rnd() * 1.1f;
                    float yScale = scale * (rocky ? 1.1f + Rnd() * 0.6f : 0.9f + Rnd() * 0.3f);
                    float yaw = Mathf.Atan2(-normal.x * side, -normal.y * side) * Mathf.Rad2Deg + (Rnd() - 0.5f) * 50f;
                    var rock = Prop(tall[rr.Next(tall.Length)], edge, g - Vector3.up * yScale * 0.45f, yaw, scale, null, keepCollider: true, scaleY: yScale);
                    rock.transform.rotation *= Quaternion.Euler((Rnd() - 0.5f) * 12f, 0f, (Rnd() - 0.5f) * 12f);
                    placedRocks.Add(g);
                    edgeCount++;
                    if (!rocky) continue;
                    // Rocky stretches: more rows up the slope behind, so the valley side reads as a cliff face.
                    float wallHere = Mathf.Lerp(a.wall, b.wall, t);
                    int rows = wallHere >= 11f ? 3 : 2;
                    for (int row = 1; row < rows; row++)
                    {
                        Vector2 q = c + normal * side * (off + row * (3.2f + Rnd() * 1.4f)) + dir * (Rnd() - 0.5f) * 2.5f;
                        if (NearChannel(q.x, q.y, 2f) || !TryGround(q.x, q.y, out Vector3 gq, out _)) continue;
                        float s2 = 3.0f + Rnd() * 1.9f;
                        float y2 = s2 * (1.2f + Rnd() * 0.6f);
                        var back = Prop(tall[rr.Next(tall.Length)], edge, gq - Vector3.up * y2 * 0.55f, yaw + (Rnd() - 0.5f) * 40f, s2, null, keepCollider: false, scaleY: y2);
                        back.transform.rotation *= Quaternion.Euler((Rnd() - 0.5f) * 14f, 0f, (Rnd() - 0.5f) * 14f);
                        placedRocks.Add(gq);
                        edgeCount++;
                    }
                }
            }
        }

        // (b) walls of the gorges and the ravine: rows of big rocks down both faces.
        foreach (var ch in channels)
        {
            if (!float.IsNaN(ch.Water) && ch.Floor > -10f) continue; // rivers and the pool: banks below
            bool gorge = ch.Floor < -10f;
            for (int s = 0; s < ch.Line.Length - 1; s++)
            {
                Vector2 a = ch.Line[s], b = ch.Line[s + 1];
                Vector2 dir = (b - a).normalized;
                Vector2 normal = new Vector2(-dir.y, dir.x);
                float len = Vector2.Distance(a, b);
                for (float d = 0f; d < len; d += 4.6f)
                {
                    Vector2 c = a + dir * d;
                    if (Mathf.Abs(c.x) > 34f) continue;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Vector2 p = c + normal * side * (ch.Half + ch.Edge * 0.55f);
                        if (Excluded(p.x, p.y) && Mathf.Abs(p.x - (ch.Name == "Gorge2" ? 0f : -2f)) < 4f) continue; // keep the bridge ends clear
                        Corridor(p.x, p.y, out float py, out _, out _, out _);
                        float rim = Height(p.x + normal.x * side * 3f, p.y + normal.y * side * 3f);
                        float[] rows = gorge ? new[] { rim - 2.5f, rim - 10f, rim - 18f } : new[] { rim - 2f, rim - 7.5f };
                        foreach (float y in rows)
                        {
                            float scale = 3.2f + Rnd() * 2.2f;
                            float yaw = Mathf.Atan2(-normal.x * side, -normal.y * side) * Mathf.Rad2Deg + (Rnd() - 0.5f) * 40f;
                            var rock = Prop(tall[rr.Next(tall.Length)], walls, new Vector3(p.x, y, p.y), yaw, scale, null, keepCollider: false, scaleY: scale * (1.2f + Rnd() * 0.5f));
                            rock.transform.rotation *= Quaternion.Euler((Rnd() - 0.5f) * 16f, 0f, (Rnd() - 0.5f) * 16f);
                            wallCount++;
                        }
                    }
                }
            }
        }

        // (c) river and pool banks: half-sunk boulders, clear of the crossings.
        foreach (var ch in channels)
        {
            if (float.IsNaN(ch.Water) || ch.Floor < -10f) continue;
            for (int s = 0; s < ch.Line.Length - 1; s++)
            {
                Vector2 a = ch.Line[s], b = ch.Line[s + 1];
                Vector2 dir = (b - a).normalized;
                Vector2 normal = new Vector2(-dir.y, dir.x);
                float len = Vector2.Distance(a, b);
                for (float d = 0f; d < len; d += 3.4f)
                {
                    Vector2 c = a + dir * d;
                    if (Mathf.Abs(c.x) < 5.5f || Mathf.Abs(c.x) > 22f) continue;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        if (Rnd() > 0.7f) continue;
                        Vector2 p = c + normal * side * (ch.Half + ch.Edge * (0.3f + Rnd() * 0.5f));
                        float scale = 0.9f + Rnd() * 0.9f;
                        var rock = Prop(MT + (Rnd() < 0.5f ? "rock_set_04" : "rock_set_01"), banks, new Vector3(p.x, ch.Water - 0.5f * scale, p.y), Rnd() * 360f, scale, null, keepCollider: true);
                        placedRocks.Add(rock.transform.position);
                        bankCount++;
                    }
                }
            }
        }
        report.AppendLine($"  rock cliffs (Jermesa rock_set_01/02/04): {edgeCount} along the corridor edges standing on the boundary line (collision meshes kept: the visible edge is the wall; " +
                          $"continuous in rocky stretches, outcrops between trees in the forest), {wallCount} in rows down the gorge and ravine walls, {bankCount} half-sunk boulders on the river and pool banks");
    }

    // =================================================================================================
    // Waterfall: scrolling water sheet, mist, roar
    // =================================================================================================

    private static void Waterfall(Transform parent, Vector3 top, Vector3 bottom, float width)
    {
        var root = new GameObject("Waterfall");
        root.transform.SetParent(parent, false);
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
        const int rows = 12, cols = 6;
        for (int i = 0; i <= rows; i++)
        {
            float k = i / (float)rows;
            Vector3 c = Vector3.Lerp(top, bottom, k) + new Vector3(-Mathf.Sin(k * Mathf.PI) * 0.9f - k * 0.8f, 0f, 0f);
            for (int j = 0; j <= cols; j++)
            {
                float s = j / (float)cols - 0.5f;
                v.Add(c + new Vector3(0f, 0f, s * width * (1f + k * 0.25f)));
                uv.Add(new Vector2(j / (float)cols, 1f - k * 2.5f));
            }
        }
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                int a = i * (cols + 1) + j, b2 = a + 1, c2 = a + cols + 1, d2 = c2 + 1;
                t.AddRange(new[] { a, c2, b2, b2, c2, d2 });
            }
        var mesh = new UnityEngine.Mesh { name = "WaterfallSheet" };
        mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        generatedMeshes.Add(mesh);
        var sheet = new GameObject("WaterfallSheet");
        sheet.transform.SetParent(root.transform, false);
        sheet.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = sheet.AddComponent<MeshRenderer>();
        mr.sharedMaterial = waterfallMat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        var scroll = sheet.AddComponent<TextureScroll>();
        var so = new SerializedObject(scroll);
        so.FindProperty("speed").vector2Value = new Vector2(0f, 1.6f);
        so.ApplyModifiedPropertiesWithoutUndo();

        var mist = new GameObject("WaterfallMist");
        mist.transform.SetParent(root.transform, false);
        mist.transform.position = bottom + new Vector3(-1.5f, 0.4f, 0f);
        var ps = mist.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 3.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.6f, 3.4f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.22f), new Color(0.9f, 0.95f, 1f, 0.12f));
        main.maxParticles = 120;
        main.gravityModifier = -0.03f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var emission = ps.emission;
        emission.rateOverTime = 26f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(2.5f, 0.5f, width);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;
        var pr = mist.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(ParticleMaterialPath);
        pr.shadowCastingMode = ShadowCastingMode.Off;
        ps.Play();
        report.AppendLine($"  Waterfall: curved sheet {width} m wide from {top} to {bottom} (Waterfall.mat, TextureScroll 1.6/s), WaterfallMist particles (120 max) at the foot");
    }

    // =================================================================================================
    // Sky: CC0 HDRI with the sun placed behind the player's right
    // =================================================================================================

    private static float skySunAzimuth = 120f, skySunElevation = 44f;

    private static void SkyAndSun(Transform lighting)
    {
        var cube = AssetDatabase.LoadAssetAtPath<Cubemap>($"{TexRoot}Sky/{SkyHdri}_4k.hdr");
        var sky = MaterialAsset(SkyMaterialPathHD, "Skybox/Cubemap", m =>
        {
            m.SetTexture("_Tex", cube);
            m.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
            m.SetFloat("_Exposure", 1.0f);
            m.SetFloat("_Rotation", 0f);
        });
        RenderSettings.skybox = sky;
        // Find the HDRI's sun (rotation 0) by rendering narrow views round the horizon at its elevation.
        float measured = MeasureSunAzimuth(sky, 47.9f);
        float rotation = Mathf.Repeat(measured - skySunAzimuth, 360f);
        sky.SetFloat("_Rotation", rotation);
        EditorUtility.SetDirty(sky);
        var sun = GameObject.Find("Lighting/Sun") ?? GameObject.Find("Directional Light");
        if (sun != null)
        {
            sun.name = "Sun";
            sun.transform.SetParent(lighting, true);
            float az = skySunAzimuth * Mathf.Deg2Rad, el = skySunElevation * Mathf.Deg2Rad;
            Vector3 toSun = new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el));
            sun.transform.rotation = Quaternion.LookRotation(-toSun, Vector3.up);
            var l = sun.GetComponent<Light>();
            l.enabled = true;
            l.color = new Color(1f, 0.95f, 0.87f);
            l.intensity = 1.7f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.85f;
            RenderSettings.sun = l;
        }
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.60f, 0.67f, 0.80f);
        RenderSettings.ambientEquatorColor = new Color(0.50f, 0.54f, 0.56f);
        RenderSettings.ambientGroundColor = new Color(0.24f, 0.25f, 0.20f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 280f;
        RenderSettings.fogColor = new Color(0.69f, 0.74f, 0.81f);
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = cube;
        RenderSettings.reflectionIntensity = 0.8f;
        report.AppendLine($"  sky: {SkyMaterialPathHD} = Skybox/Cubemap with the CC0 Poly Haven HDRI '{SkyHdri}' (4K, midday cumulus); its sun measured at azimuth {measured:F0}° and rotated by {rotation:F0}° " +
                          $"so it stands behind the player's right (azimuth {skySunAzimuth}°); Lighting/Sun aimed from the same direction at {skySunElevation}° elevation, warm white 1.7, soft shadows; " +
                          "ambient Trilight sampled from the HDRI (sky 0.60/0.67/0.80, horizon 0.50/0.54/0.56, ground 0.24/0.25/0.20); fog Linear 45-280 m in the HDRI's horizon colour (0.69,0.74,0.81); reflections from the HDRI cubemap at 0.8");
    }

    private static float MeasureSunAzimuth(Material sky, float elevation)
    {
        var go = new GameObject("SunProbeCam") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        cam.cullingMask = 0;
        cam.fieldOfView = 12f;
        cam.farClipPlane = 10f;
        var skyComp = go.AddComponent<Skybox>();
        skyComp.material = sky;
        var rt = new RenderTexture(16, 16, 16, RenderTextureFormat.ARGBHalf);
        var tex = new Texture2D(16, 16, TextureFormat.RGBAHalf, false);
        cam.targetTexture = rt;
        float best = 0f, bestLum = -1f;
        for (int pass = 0; pass < 2; pass++)
        {
            float from = pass == 0 ? 0f : best - 6f, to = pass == 0 ? 360f : best + 6f, step = pass == 0 ? 6f : 1f;
            for (float az = from; az < to; az += step)
            {
                go.transform.rotation = Quaternion.Euler(-elevation, az, 0f);
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 16, 16), 0, 0);
                tex.Apply();
                float lum = 0f;
                foreach (var c in tex.GetPixels()) lum += c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f;
                if (lum > bestLum) { bestLum = lum; best = az; }
            }
        }
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
        return Mathf.Repeat(best, 360f);
    }
}
