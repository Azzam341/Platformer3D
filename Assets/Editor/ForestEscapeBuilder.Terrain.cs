using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ForestEscape terrain and level extension.
///
/// The level is laid out in "design" coordinates (the original 460 m layout). Three new sections are inserted by
/// shifting everything north of them: the waterfall pool (100 m after the gorge bridge), the rock canyon (80 m
/// between the pine grove and the cave-mouth arena) and, 2026-12-14, the mossy hollow (80 m after the canyon). Build order: terrain in design space → existing sections
/// placed → every placed object moved north by its section's shift → terrain rebuilt in world space (with the
/// new sections' corridor and pool) → new sections, cliffs, vegetation, grass built in world space.
///
/// The ground is Unity Terrain (4 tiles of 200 x 200 m, 513 heightmap, 0.39 m between samples) with four CC0
/// Poly Haven layers (grass, forest path, rock, riverbed; height-blended mask maps) and detail grass.
/// </summary>
public static partial class ForestEscapeBuilder
{
    private const string TerrainFolder = Folder + "/Terrain";
    private const string TexRoot = Folder + "/Textures/";
    private const string TerrainLitMaterialPath = Folder + "/ForestTerrainLit.mat";
    private const float TerrainX0 = -100f, TerrainZ0 = -60f, TileSize = 200f, TerrainY0 = -32f, TerrainHeight = 110f;
    private const int TilesZ = 5, HeightRes = 513, AlphaRes = 512, DetailRes = 512; // 5 tiles: the level ends at z ~720 since the hollow

    // =================================================================================================
    // Extension: sections inserted into the design layout
    // =================================================================================================

    private struct Insert { public float At, Length; public Insert(float at, float length) { At = at; Length = length; } }

    /// <summary>Design z where a section is inserted, and its length. Everything at or after At moves north.
    /// The canyon and the hollow are both inserted at design z 403 (one after the other: canyon 503..583, hollow 583..663).</summary>
    private static readonly Insert[] Inserts = { new Insert(373.5f, 100f), new Insert(403f, 80f), new Insert(403f, 80f) };

    private static float ShiftOf(float designZ)
    {
        float d = 0f;
        foreach (var i in Inserts) if (designZ >= i.At) d += i.Length;
        return d;
    }

    /// <summary>World z of a design z.</summary>
    private static float W(float designZ) => designZ + ShiftOf(designZ);

    /// <summary>Waterfall pool (world z 373.5..473.5): down into a basin, across a pool under a waterfall, back up.</summary>
    private static readonly PathPoint[] WaterfallPath =
    {
        new PathPoint(0f, 377f, 8.0f, 6f, 8f),
        new PathPoint(-1f, 387f, 7.2f, 7f, 9f),
        new PathPoint(0f, 398f, 6.5f, 9f, 11f),
        new PathPoint(0f, 422f, 6.5f, 9f, 12f),
        new PathPoint(0f, 446f, 6.7f, 9f, 11f),
        new PathPoint(-1f, 458f, 7.6f, 7f, 9f),
        new PathPoint(-2f, 469f, 8.3f, 8f, 7f),
    };

    /// <summary>Rock canyon (world z 503..583): a narrow, high-walled canyon on the cliff top.</summary>
    private static readonly PathPoint[] CanyonPath =
    {
        new PathPoint(0f, 506f, 8.5f, 5f, 12f),
        new PathPoint(2f, 517f, 8.5f, 6f, 15f),
        new PathPoint(-1f, 531f, 8.5f, 8f, 16f),
        new PathPoint(0f, 546f, 8.5f, 8f, 16f),
        new PathPoint(2f, 560f, 8.5f, 6f, 15f),
        new PathPoint(0f, 572f, 8.5f, 5f, 14f),
        new PathPoint(0f, 580f, 8.5f, 5f, 10f),
    };

    /// <summary>
    /// Mossy hollow (world z 583..663, 2026-12-14): the path dips from the canyon into a green hollow with a deep
    /// stream crossed on stepping stones (walkers wait on the far bank, a bat over the water), then climbs back to
    /// the cliff top before the drop into the cave-mouth arena.
    /// </summary>
    private static readonly PathPoint[] HollowPath =
    {
        new PathPoint(0f, 588f, 8.5f, 5f, 11f),
        new PathPoint(-2f, 597f, 7.9f, 7f, 10f),
        new PathPoint(-3f, 608f, 7.0f, 10f, 9f),
        new PathPoint(-1f, 619f, 6.8f, 10f, 9f),
        new PathPoint(1f, 630f, 6.8f, 10f, 9f),
        new PathPoint(3f, 642f, 7.4f, 9f, 9f),
        new PathPoint(2f, 652f, 8.2f, 6f, 10f),
        new PathPoint(0f, 659f, 8.5f, 5f, 10f),
    };

    /// <summary>The hollow's stream: deep enough that falling in is a fall (respawn on the south bank).</summary>
    private static readonly Channel HollowStream = new Channel
    {
        Name = "HollowStream", Half = 4.5f, Edge = 1.5f, Floor = 3.8f, Water = 6.0f,
        Line = new[] { new Vector2(-45f, 628f), new Vector2(-10f, 625f), new Vector2(10f, 623f), new Vector2(45f, 620f) },
    };

    private static readonly Channel Pool = new Channel
    {
        Name = "WaterfallPool", Half = 11f, Edge = 2f, Floor = 3.2f, Water = 5.0f,
        Line = new[] { new Vector2(-24f, 422f), new Vector2(15f, 422f) },
    };

    private static PathPoint[] WorldPath()
    {
        var list = new List<PathPoint>();
        foreach (var p in DesignPath) { var q = p; q.z = W(p.z); list.Add(q); }
        list.AddRange(WaterfallPath);
        list.AddRange(CanyonPath);
        list.AddRange(HollowPath);
        list.Sort((a, b) => a.z.CompareTo(b.z));
        return list.ToArray();
    }

    private static Channel[] WorldChannels()
    {
        var list = new List<Channel>();
        foreach (var c in DesignChannels)
            list.Add(new Channel { Name = c.Name, Half = c.Half, Edge = c.Edge, Floor = c.Floor, Water = c.Water, Line = c.Line.Select(v => new Vector2(v.x, W(v.y))).ToArray() });
        list.Add(Pool);
        list.Add(HollowStream);
        return list.ToArray();
    }

    private static readonly HashSet<Transform> groups = new HashSet<Transform>();
    private static readonly List<(Transform t, float oldGround)> shiftedGround = new List<(Transform, float)>();

    /// <summary>Moves every placed object (not the group containers) north by the shift of its section.</summary>
    private static void ShiftToWorld(params Transform[] roots)
    {
        int moved = 0;
        foreach (var root in roots) moved += ShiftChildren(root);
        for (int i = 0; i < exclusions.Count; i++) exclusions[i] = (new Vector2(exclusions[i].c.x, W(exclusions[i].c.y)), exclusions[i].r);
        Physics.SyncTransforms();
        report.AppendLine($"  level extension: inserted the waterfall pool (100 m at design z {Inserts[0].At}) and the rock canyon (80 m at design z {Inserts[1].At}); " +
                          $"and the mossy hollow (80 m, also at design z {Inserts[2].At}, after the canyon); " +
                          $"{moved} placed objects moved north by their section's shift (grove +100 m, arena and cave +260 m); level now about 720 m. " +
                          $"Positions logged above this line are design positions: add 100 m to z for design z >= {Inserts[0].At} and 260 m for z >= {Inserts[1].At}");
    }

    private static int ShiftChildren(Transform group)
    {
        int n = 0;
        foreach (var child in group.Cast<Transform>().ToList())
        {
            if (groups.Contains(child)) { n += ShiftChildren(child); continue; }
            float dz = ShiftOf(child.position.z);
            if (dz == 0f) continue;
            if (TryGround(child.position.x, child.position.z, out Vector3 g0, out _)) shiftedGround.Add((child, g0.y));
            child.position += new Vector3(0f, 0f, dz);
            n++;
        }
        return n;
    }

    /// <summary>
    /// The ground's small undulations depend on absolute position, so a moved section sits on slightly different
    /// ground: lift or lower every moved object by the change in ground height under it.
    /// </summary>
    private static void ReGroundShifted()
    {
        int n = 0;
        float worst = 0f;
        foreach (var (t, oldGround) in shiftedGround)
        {
            if (t == null || !TryGround(t.position.x, t.position.z, out Vector3 g1, out _)) continue;
            float dy = g1.y - oldGround;
            if (Mathf.Abs(dy) < 0.005f) continue;
            t.position += Vector3.up * dy;
            worst = Mathf.Max(worst, Mathf.Abs(dy));
            n++;
        }
        shiftedGround.Clear();
        Physics.SyncTransforms();
        report.AppendLine($"  moved sections re-seated on the final ground: {n} objects adjusted (largest change {worst:F2} m)");
    }

    // =================================================================================================
    // Unity Terrain
    // =================================================================================================

    private static readonly List<Terrain> terrains = new List<Terrain>();

    /// <summary>Builds (or rebuilds) the terrain tiles from the active corridor and channels.</summary>
    private static void BuildTerrainTiles(Transform parent, bool final)
    {
        foreach (var t in terrains)
        {
            if (t == null) continue;
            terrainColliders.Remove(t.GetComponent<TerrainCollider>());
            Object.DestroyImmediate(t.gameObject);
        }
        terrains.Clear();

        TerrainLayer[] layers = null;
        Material litMaterial = null;
        DetailPrototype[] details = null;
        if (final)
        {
            EnsureFolder(Folder, "Terrain");
            foreach (var old in AssetDatabase.FindAssets("t:TerrainData", new[] { TerrainFolder })) AssetDatabase.DeleteAsset(AssetDatabase.GUIDToAssetPath(old));
            layers = new[]
            {
                TerrainLayerAsset("leafy_grass", new Vector2(3.2f, 3.2f), 0.45f, new Vector4(0.94f, 1.0f, 0.86f, 1f)),
                TerrainLayerAsset("forest_ground_04", new Vector2(3f, 3f), 0.5f),
                TerrainLayerAsset("rock_face_03", new Vector2(7f, 7f), 0.6f),
                TerrainLayerAsset("river_small_rocks", new Vector2(2.5f, 2.5f), 0.9f),
            };
            litMaterial = MaterialAsset(TerrainLitMaterialPath, "Universal Render Pipeline/Terrain/Lit", m =>
            {
                m.SetFloat("_EnableHeightBlend", 1f);
                m.SetFloat("_HeightTransition", 0.35f);
                m.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
                m.EnableKeyword("_NORMALMAP");
                m.EnableKeyword("_MASKMAP");
                m.SetFloat("_EnableInstancedPerPixelNormal", 1f);
                m.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            });
            details = new[]
            {
                GrassPrototype(Generated("GrassBlades.png"), 0.35f, 0.65f, 0.28f, 0.62f),
                GrassPrototype(Generated("GrassFlowers.png"), 0.35f, 0.6f, 0.3f, 0.55f),
            };
        }

        float step = TileSize / (HeightRes - 1);
        for (int tz = 0; tz < TilesZ; tz++)
        {
            float x0 = TerrainX0, z0 = TerrainZ0 + tz * TileSize;
            var td = new TerrainData { heightmapResolution = HeightRes };
            td.size = new Vector3(TileSize, TerrainHeight, TileSize);
            var heights = new float[HeightRes, HeightRes];
            for (int j = 0; j < HeightRes; j++)
                for (int i = 0; i < HeightRes; i++)
                    heights[j, i] = Mathf.Clamp01((Height(x0 + i * step, z0 + j * step) - TerrainY0) / TerrainHeight);
            td.SetHeights(0, 0, heights);

            if (final)
            {
                td.terrainLayers = layers;
                td.alphamapResolution = AlphaRes;
                td.baseMapResolution = 1024;
                var alpha = new float[AlphaRes, AlphaRes, 4];
                var detailGrass = new int[DetailRes, DetailRes];
                var detailFlowers = new int[DetailRes, DetailRes];
                for (int j = 0; j < AlphaRes; j++)
                    for (int i = 0; i < AlphaRes; i++)
                    {
                        float u = (i + 0.5f) / AlphaRes, v = (j + 0.5f) / AlphaRes;
                        float x = x0 + u * TileSize, z = z0 + v * TileSize;
                        float h = td.GetInterpolatedHeight(u, v) + TerrainY0;
                        Vector4 s = Splat(x, z, h, td.GetSteepness(u, v));
                        alpha[j, i, 0] = s.x; alpha[j, i, 1] = s.y; alpha[j, i, 2] = s.z; alpha[j, i, 3] = s.w;
                    }
                td.SetAlphamaps(0, 0, alpha);
                td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode); // values = grass cards per cell (the default coverage mode reads them as 0..255)
                td.SetDetailResolution(DetailRes, 16);
                td.detailPrototypes = details;
                for (int j = 0; j < DetailRes; j++)
                    for (int i = 0; i < DetailRes; i++)
                    {
                        float u = (i + 0.5f) / DetailRes, v = (j + 0.5f) / DetailRes;
                        float x = x0 + u * TileSize, z = z0 + v * TileSize;
                        float h = td.GetInterpolatedHeight(u, v) + TerrainY0;
                        Vector4 s = Splat(x, z, h, td.GetSteepness(u, v));
                        GrassDensity(x, z, s, out detailGrass[j, i], out detailFlowers[j, i], i, j, tz);
                    }
                td.SetDetailLayer(0, 0, 0, detailGrass);
                td.SetDetailLayer(0, 0, 1, detailFlowers);
                td.wavingGrassStrength = 0.35f;
                td.wavingGrassAmount = 0.35f;
                td.wavingGrassSpeed = 0.45f;
                td.wavingGrassTint = new Color(0.86f, 0.9f, 0.78f);
                AssetDatabase.CreateAsset(td, $"{TerrainFolder}/ForestTerrain_{tz}.asset");
            }

            var go = Terrain.CreateTerrainGameObject(td);
            go.name = $"Terrain_{tz}";
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x0, TerrainY0, z0);
            var terrain = go.GetComponent<Terrain>();
            if (final)
            {
                terrain.materialTemplate = litMaterial;
                terrain.heightmapPixelError = 4f;
                terrain.basemapDistance = 160f;
                terrain.drawInstanced = true;
                terrain.detailObjectDistance = 70f;
                terrain.detailObjectDensity = 1f;
                terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            terrains.Add(terrain);
            terrainColliders.Add(go.GetComponent<TerrainCollider>());
        }
        for (int i = 0; i < terrains.Count; i++)
            terrains[i].SetNeighbors(null, i < terrains.Count - 1 ? terrains[i + 1] : null, null, i > 0 ? terrains[i - 1] : null);
        Physics.SyncTransforms();
        if (final)
            report.AppendLine($"  terrain: {TilesZ} Unity Terrain tiles (Environment/Terrain/Terrain_0..{TilesZ - 1}, 200 x 200 m from x {TerrainX0}, z {TerrainZ0}; heightmap {HeightRes} = 0.39 m; height range {TerrainY0}..{TerrainY0 + TerrainHeight}); " +
                              $"TerrainData in {TerrainFolder}; material {TerrainLitMaterialPath} (URP Terrain Lit, height blend 0.35, per-pixel normals, instanced); layers leafy_grass 3.2 m (slightly greened), forest_ground_04 3 m (the trail), " +
                              "rock_face_03 7 m (slopes over 38°), river_small_rocks 2.5 m (river beds); detail grass GrassBlades (1-2 small cards per 0.39 m cell, feathered at the trail) + GrassFlowers in the meadows (instance-count scatter, resolution 512 per tile, waving), drawn to 70 m");
    }

    /// <summary>Splat weights (grass, path, rock, riverbed) at a world point.</summary>
    private static Vector4 Splat(float x, float z, float h, float steepness)
    {
        Corridor(x, z, out float py, out float e, out _, out float centre);
        float bed = 0f;
        foreach (var c in channels)
        {
            float d = DistanceToLine(c.Line, x, z);
            if (d > c.Half + c.Edge + 1f) continue;
            if (!float.IsNaN(c.Water) && h < c.Water + 0.55f) bed = 1f;
            else if (float.IsNaN(c.Water) && h < c.Floor + 2.5f) bed = Mathf.Max(bed, 0.7f);
        }
        if (h < -14f) bed = 1f; // gorge floors
        float trail = 1.45f + Noise(x, z, 0.2f, 9f) * 1.3f;
        float pathW = e < 0.6f && py > -1f ? 1f - Smooth01((centre - trail) / 1.1f) : 0f;
        float worn = Mathf.Clamp01((Noise(x, z, 0.11f, 41f) - 0.25f) * 3.5f) * (e < 0f ? 0.25f : 0.08f);
        pathW = Mathf.Max(pathW, worn);
        float rock = Smooth01((steepness - 38f) / 12f); // only real cliffs: the rock meshes cover the steepest faces
        float wRock = rock;
        float wBed = bed * (1f - wRock);
        float wPath = pathW * (1f - wRock) * (1f - bed);
        float wGrass = Mathf.Max(0f, 1f - wRock - wBed - wPath);
        float sum = wGrass + wPath + wRock + wBed;
        return new Vector4(wGrass, wPath, wRock, wBed) / Mathf.Max(1e-4f, sum);
    }

    private static void GrassDensity(float x, float z, Vector4 s, out int grass, out int flowers, int i, int j, int tile)
    {
        grass = 0; flowers = 0;
        if (s.x < 0.5f) return;                                   // not grass ground (path, rock, riverbed)
        if (x > -6f && x < 6f && z > -9f && z < 7f) return;       // the lab apron
        Corridor(x, z, out _, out float e, out _, out float centre);
        float edgeFade = e < 0f ? Mathf.Clamp01((centre - 1.9f) / 1.4f) : 1f; // feathered towards the trail
        if (Hash01(i, j, 70 + tile) > edgeFade) return;
        float n = Noise(x, z, 0.09f, 61f);
        grass = e < -2f ? (n > -0.15f ? 2 : 1) : 2;               // open clearings patchier, edges and slopes full
        if (e > 9f) grass = 1;
        bool meadow = (z > 55f && z < 90f) || (z > 118f && z < 142f) || (z > 192f && z < 222f) || (z > 470f && z < 500f) || (z > 596f && z < 616f) || (z > 632f && z < 656f);
        if (meadow && Noise(x, z, 0.07f, 77f) > 0.12f && Hash01(i, j, 90 + tile) < 0.45f) flowers = 1;
    }

    private static DetailPrototype GrassPrototype(Texture2D texture, float minW, float maxW, float minH, float maxH)
    {
        return new DetailPrototype
        {
            prototypeTexture = texture,
            renderMode = DetailRenderMode.Grass,
            usePrototypeMesh = false,
            minWidth = minW, maxWidth = maxW, minHeight = minH, maxHeight = maxH,
            noiseSpread = 0.35f,
            healthyColor = new Color(0.74f, 0.80f, 0.62f),
            dryColor = new Color(0.80f, 0.74f, 0.52f),
            useInstancing = false,
        };
    }

    private static TerrainLayer TerrainLayerAsset(string slug, Vector2 tile, float smoothness, Vector4? tint = null)
    {
        string path = $"{TerrainFolder}/{slug}.terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }
        layer.diffuseTexture = Tex(slug, "diffuse");
        layer.normalMapTexture = Tex(slug, "nor_gl");
        layer.maskMapTexture = Tex(slug, "mask");
        layer.tileSize = tile;
        layer.normalScale = 1f;
        layer.metallic = 0f;
        layer.smoothness = 0f;
        layer.maskMapRemapMin = Vector4.zero;
        layer.maskMapRemapMax = new Vector4(1f, 1f, 1f, smoothness);
        layer.diffuseRemapMin = Vector4.zero;
        layer.diffuseRemapMax = tint ?? Vector4.one;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    private static Texture2D Tex(string slug, string map)
    {
        foreach (var ext in new[] { "jpg", "png" })
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexRoot}{slug}/{slug}_{map}_2k.{ext}");
            if (t != null) return t;
        }
        report.AppendLine($"  WARNING: texture missing {slug} {map}");
        return null;
    }

    private static Texture2D Generated(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(TexRoot + "Generated/" + file);

    /// <summary>Import settings for the downloaded and generated textures (only reimports what changed).</summary>
    private static void EnsureTextureImports()
    {
        int changed = 0;
        void Set(string path, System.Func<TextureImporter, bool> apply)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter imp)) return;
            if (apply(imp)) { imp.SaveAndReimport(); changed++; }
        }
        foreach (var dir in AssetDatabase.GetSubFolders(Folder + "/Textures"))
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                string f = System.IO.Path.GetFileName(p);
                if (dir.EndsWith("/Sky")) continue;
                Set(p, imp =>
                {
                    bool c = false;
                    bool normal = f.Contains("_nor_gl_") || f == "WaterNormal.png";
                    bool mask = f.Contains("_mask_");
                    bool alphaCard = f.StartsWith("Grass") || f == "ChainLink.png" || f == "WaterfallStreaks.png";
                    var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    if (imp.textureType != type) { imp.textureType = type; c = true; }
                    if (mask && imp.sRGBTexture) { imp.sRGBTexture = false; c = true; }
                    if (imp.maxTextureSize != 2048) { imp.maxTextureSize = 2048; c = true; }
                    if (imp.anisoLevel != 4) { imp.anisoLevel = 4; c = true; }
                    if (alphaCard && !imp.alphaIsTransparency) { imp.alphaIsTransparency = true; c = true; }
                    if (alphaCard && f != "WaterfallStreaks.png" && !imp.mipMapsPreserveCoverage) { imp.mipMapsPreserveCoverage = true; imp.alphaTestReferenceValue = 0.4f; c = true; }
                    if (f.StartsWith("Grass") && imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; c = true; }
                    return c;
                });
            }
        }
        string sky = $"{TexRoot}Sky/{SkyHdri}_4k.hdr";
        Set(sky, imp =>
        {
            bool c = false;
            if (imp.textureShape != TextureImporterShape.TextureCube) { imp.textureShape = TextureImporterShape.TextureCube; c = true; }
            var settings = new TextureImporterSettings();
            imp.ReadTextureSettings(settings);
            if (settings.generateCubemap != TextureImporterGenerateCubemap.AutoCubemap) { settings.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap; imp.SetTextureSettings(settings); c = true; }
            if (imp.maxTextureSize != 4096) { imp.maxTextureSize = 4096; c = true; }
            if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; c = true; }
            return c;
        });
        report.AppendLine($"  texture imports: {changed} reimported (normal maps as Normal Map, mask maps linear, max 2048, aniso 4; grass, chain-link and waterfall cards alpha-is-transparency with coverage-preserving mips; sky HDRI as a 4K cubemap)");
    }

    // =================================================================================================
    // Invisible boundary walls (collider-only meshes, layer Ignore Raycast)
    // =================================================================================================

    /// <summary>
    /// Invisible walls on the line BoundaryOffset outside the corridor edge (2026-12-14: rebuilt as truly vertical
    /// walls). The line is traced through a 2 m grid with marching squares and each piece is extruded straight up
    /// from 4 m under the ground to 40 m above the path, so no part of a wall leans and nothing can stand on it.
    /// The old walls joined grid corners and so leaned a little in places, which a jumping player could climb.
    /// The group carries <see cref="NonWalkableSurface"/>: the player slides off it even at a corner.
    /// </summary>
    private static void BuildBoundary(Transform parent)
    {
        const float x0 = -98f, x1 = 98f, z0 = -58f, z1 = 818f;
        int nx = Mathf.RoundToInt((x1 - x0) / Cell), nz = Mathf.RoundToInt((z1 - z0) / Cell);
        var f = new float[nx + 1, nz + 1];      // signed distance to the wall line (> 0 outside)
        var lo = new float[nx + 1, nz + 1];     // wall bottom
        var hi = new float[nx + 1, nz + 1];     // wall top
        for (int i = 0; i <= nx; i++)
            for (int j = 0; j <= nz; j++)
            {
                float x = x0 + i * Cell, z = z0 + j * Cell;
                Corridor(x, z, out float y, out float e, out _, out _);
                f[i, j] = e - BoundaryOffset;
                float g = Mathf.Abs(f[i, j]) < 6f ? Height(x, z) : y;
                lo[i, j] = Mathf.Min(g, y) - 4f;
                hi[i, j] = Mathf.Max(g, y) + 40f;
            }
        parent.gameObject.AddComponent<NonWalkableSurface>();
        int quads = 0;
        for (int cx = 0; cx < nx; cx += ChunkCells)
            for (int cz = 0; cz < nz; cz += ChunkCells)
            {
                var v = new List<Vector3>();
                var t = new List<int>();
                for (int i = cx; i < Mathf.Min(nx, cx + ChunkCells); i++)
                    for (int j = cz; j < Mathf.Min(nz, cz + ChunkCells); j++)
                    {
                        // Corners a(i,j) b(i+1,j) c(i+1,j+1) d(i,j+1); edges e0 a-b, e1 b-c, e2 c-d, e3 d-a.
                        var ci = new[] { i, i + 1, i + 1, i };
                        var cj = new[] { j, j, j + 1, j + 1 };
                        int inside = 0;
                        for (int k = 0; k < 4; k++) if (f[ci[k], cj[k]] > 0f) inside++;
                        if (inside == 0 || inside == 4) continue;
                        var cross = new (Vector3 p, float lo, float hi)?[4];
                        for (int k = 0; k < 4; k++)
                        {
                            int a = k, b = (k + 1) % 4;
                            float fa = f[ci[a], cj[a]], fb = f[ci[b], cj[b]];
                            if ((fa > 0f) == (fb > 0f)) continue;
                            float u = fa / (fa - fb);
                            Vector3 pa = new Vector3(x0 + ci[a] * Cell, 0f, z0 + cj[a] * Cell), pb = new Vector3(x0 + ci[b] * Cell, 0f, z0 + cj[b] * Cell);
                            cross[k] = (Vector3.Lerp(pa, pb, u), Mathf.Lerp(lo[ci[a], cj[a]], lo[ci[b], cj[b]], u), Mathf.Lerp(hi[ci[a], cj[a]], hi[ci[b], cj[b]], u));
                        }
                        var segments = new List<(int, int)>();
                        bool saddle = cross[0].HasValue && cross[1].HasValue && cross[2].HasValue && cross[3].HasValue;
                        if (saddle)
                        {
                            float centre = (f[ci[0], cj[0]] + f[ci[1], cj[1]] + f[ci[2], cj[2]] + f[ci[3], cj[3]]) * 0.25f;
                            if ((centre > 0f) == (f[ci[1], cj[1]] > 0f)) { segments.Add((3, 0)); segments.Add((1, 2)); }
                            else { segments.Add((0, 1)); segments.Add((2, 3)); }
                        }
                        else
                        {
                            int first = -1;
                            for (int k = 0; k < 4; k++)
                                if (cross[k].HasValue) { if (first < 0) first = k; else segments.Add((first, k)); }
                        }
                        foreach (var (sa, sb) in segments)
                        {
                            var A = cross[sa].Value;
                            var B = cross[sb].Value;
                            int k = v.Count;
                            v.Add(new Vector3(A.p.x, A.lo, A.p.z)); v.Add(new Vector3(B.p.x, B.lo, B.p.z));
                            v.Add(new Vector3(B.p.x, B.hi, B.p.z)); v.Add(new Vector3(A.p.x, A.hi, A.p.z));
                            t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3, k, k + 2, k + 1, k, k + 3, k + 2 }); // both faces
                            quads++;
                        }
                    }
                if (t.Count == 0) continue;
                var mesh = new UnityEngine.Mesh { name = $"ForestBoundary_{cx:000}_{cz:000}" };
                mesh.SetVertices(v);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                generatedMeshes.Add(mesh);
                var go = new GameObject($"Boundary_{cx:000}_{cz:000}");
                go.layer = BoundaryLayer;
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        report.AppendLine($"  boundary: Environment/BoundaryWalls/Boundary_* collider-only meshes (layer Ignore Raycast, NonWalkableSurface on the group): {quads} vertical wall pieces traced along the line {BoundaryOffset} m outside the corridor edge " +
                          "(marching squares on a 2 m grid, both faces), each from 4 m below the ground to 40 m above the path, all round the level (start and cave ends closed); the rock cliffs stand on this line");
    }

    // =================================================================================================
    // Escape check: from every few metres of the path, casts sideways must hit a wall or cliff
    // =================================================================================================

    private static void CheckBoundaries()
    {
        int casts = 0, leaks = 0;
        var where = new List<string>();
        for (int s = 0; s < path.Length - 1; s++)
        {
            var a = path[s];
            var b = path[s + 1];
            Vector2 dir = new Vector2(b.x - a.x, b.z - a.z);
            float len = dir.magnitude;
            if (len < 0.1f) continue;
            dir /= len;
            Vector3 fwd = new Vector3(dir.x, 0f, dir.y);
            for (float d = 0f; d < len; d += 3f)
            {
                float t = d / len;
                float w = Mathf.Lerp(a.w, b.w, t);
                Vector3 c = new Vector3(Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), Mathf.Lerp(a.z, b.z, t));
                foreach (float side in new[] { -1f, 1f })
                    foreach (float angle in new[] { 50f, 70f, 90f, 110f, 130f })
                        foreach (float up in new[] { 1.0f, 2.6f })
                        {
                            Vector3 dirOut = Quaternion.Euler(0f, angle * side, 0f) * fwd;
                            Vector3 origin = c + Vector3.up * up;
                            float reach = w + BoundaryOffset + 14f;
                            casts++;
                            float free = Physics.SphereCast(origin, 0.3f, dirOut, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore) ? hit.distance : reach;
                            bool outside = false;
                            for (float k = 1f; k <= free; k += 1f)
                            {
                                Vector3 q = origin + dirOut * k;
                                Corridor(q.x, q.z, out _, out float qe, out _, out _);
                                if (qe > BoundaryOffset + 1f) { outside = true; break; }
                            }
                            if (!outside) continue; // stopped by a wall or cliff, or still inside the playable corridor (a bend)
                            leaks++;
                            if (where.Count < 12) where.Add($"({c.x:F0},{c.y:F0},{c.z:F0}) dir {angle * side:F0}");
                        }
            }
        }
        report.AppendLine($"  CHECK boundaries: {casts} sideways sphere casts (r 0.3, 1.0 and 2.6 m above the path, every 3 m, 50-130° either side): {leaks} got more than 1 m past the boundary line without hitting a wall or cliff" +
                          (where.Count > 0 ? " at " + string.Join("; ", where) : ""));
    }
}
