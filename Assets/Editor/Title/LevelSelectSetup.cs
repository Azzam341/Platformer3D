using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Level select data and tools (2026-12-15). <see cref="Levels"/> is the one list of levels the title's level select
/// shows, in story order (the Chapter 02 chase was added the same day): add a level here, render its thumbnail
/// (Title/3) and rebuild the title (Title/2). TitleScreenBuilder builds one card per entry.
/// </summary>
public static class LevelSelectSetup
{
    public const string ThumbDir = "Assets/Level/Title/LevelThumbs";

    /// <summary>
    /// False (2026-12-15): every level is open in the level select, for development and testing. True: a level opens
    /// once it has been reached in the story (or the one before it was finished); rebuild the title (Title > 2) after
    /// changing this.
    /// </summary>
    public const bool LockUnreachedLevels = false;

    public class LevelInfo
    {
        public string Scene, Kicker, Name, Objective;
        public bool AlwaysOpen, OpenWhenGunFound;
        public Vector3 ShotPosition, ShotEuler;
        /// <summary>Scene objects hidden while the thumbnail is rendered (hazard skulls, pickups).</summary>
        public string[] HideForShot = new string[0];
        /// <summary>
        /// A level whose world is built only at run time (the endless chase road) takes its card image from an
        /// illustration instead: this PNG, cropped to the card's shape around <see cref="ThumbArtCentreY"/>.
        /// </summary>
        public string ThumbArt;
        public float ThumbArtCentreY = 0.5f;
        /// <summary>The card's status line shows the best distance (endless levels) instead of CLEARED / best time.</summary>
        public bool ShowBestDistance;
    }

    public static readonly LevelInfo[] Levels =
    {
        new LevelInfo
        {
            Scene = "SciFiFacility", Kicker = "PROLOGUE", Name = "THE FACILITY", Objective = "Wake in the lab and break out, room by room.",
            AlwaysOpen = true, ShotPosition = new Vector3(0f, 2.6f, 1f), ShotEuler = new Vector3(6f, 0f, 0f),
        },
        new LevelInfo
        {
            Scene = "ForestEscape", Kicker = "CHAPTER 01", Name = "THE FOREST", Objective = "Cross rivers, gorges and the hollow to the cave.",
            OpenWhenGunFound = true, ShotPosition = new Vector3(-9f, 5.5f, 86f), ShotEuler = new Vector3(14f, 30f, 0f),
            HideForShot = new[] { "LevelTriggers/FallHazardMarkers", "Pickups" },
        },
        new LevelInfo
        {
            Scene = "ForestChase", Kicker = "CHAPTER 02", Name = "THE AWAKENING", Objective = "Outrun the giant down the endless forest road.",
            ThumbArt = "Assets/Story/Chapter02/Panels/ch02_12_hero.png", ThumbArtCentreY = 0.47f, ShowBestDistance = true,
        },
    };

    public static string ThumbPath(string scene) => $"{ThumbDir}/{scene}.png";

    [MenuItem("Platformer3D/Title/3. Render Level Select Thumbnails (then run Title > 2)")]
    public static void RenderMenu() => Debug.Log(RenderThumbnails());

    [MenuItem("Platformer3D/Progress/Open All Levels in the Level Select (development)")]
    public static void OpenAllMenu()
    {
        foreach (var l in Levels) GameProgress.MarkReached(l.Scene);
        Debug.Log("Level select: every level marked as reached (PlayerPrefs).");
    }

    [MenuItem("Platformer3D/Progress/Reset Level Select Progress (reached, cleared, best times)")]
    public static void ResetMenu()
    {
        var scenes = new string[Levels.Length];
        for (int i = 0; i < Levels.Length; i++) scenes[i] = Levels[i].Scene;
        GameProgress.ResetLevels(scenes);
        Debug.Log("Level select: reached / cleared / best-time flags removed. (The forest still opens while the blaster is unlocked: Story > Reset Story Progress locks it.)");
    }

    /// <summary>
    /// Opens each level (not saved), hides its hazard markers and pickups, renders the card image from
    /// <see cref="LevelInfo.ShotPosition"/> with the level's own camera settings (post-processing), and saves it as a
    /// 1024 x 440 sprite in <see cref="ThumbDir"/>. Reopens the scene that was open before.
    /// </summary>
    public static string RenderThumbnails()
    {
        var sb = new StringBuilder("LevelSelectSetup.RenderThumbnails\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previous = active.path;
        Directory.CreateDirectory(ThumbDir);
        foreach (var level in Levels)
        {
            if (!string.IsNullOrEmpty(level.ThumbArt)) { sb.AppendLine("  " + ThumbFromArt(level)); continue; }
            string scenePath = $"Assets/Scenes/{level.Scene}.unity";
            if (!File.Exists(scenePath)) { sb.AppendLine($"  SKIPPED {level.Scene}: {scenePath} not found"); continue; }
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            var hidden = new System.Collections.Generic.List<GameObject>();
            foreach (var p in level.HideForShot)
            {
                var go = GameObject.Find(p);
                if (go != null && go.activeSelf) { go.SetActive(false); hidden.Add(go); }
            }
            RenderTo(ThumbPath(level.Scene), level.ShotPosition, Quaternion.Euler(level.ShotEuler));
            foreach (var go in hidden) go.SetActive(true);
            sb.AppendLine($"  {ThumbPath(level.Scene)}: {level.Scene} from {level.ShotPosition} rot {level.ShotEuler}, FOV 55, hidden [{string.Join(", ", level.HideForShot)}] (scene not saved)");
        }
        AssetDatabase.Refresh();
        foreach (var level in Levels)
        {
            if (!(AssetImporter.GetAtPath(ThumbPath(level.Scene)) is TextureImporter ti)) continue;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = false;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 1024;
            ti.SaveAndReimport();
        }
        sb.AppendLine("  imported as Sprite (single, no mipmaps, clamp, max 1024)");
        if (!string.IsNullOrEmpty(previous)) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    /// <summary>Renders one level's card image (an art-based one does not open its scene). Imports it as a sprite.</summary>
    public static string RenderThumbnail(string scene)
    {
        foreach (var level in Levels)
        {
            if (level.Scene != scene) continue;
            if (string.IsNullOrEmpty(level.ThumbArt)) return $"  {scene}: not art-based, use Title > 3";
            string r = ThumbFromArt(level);
            AssetDatabase.Refresh();
            if (AssetImporter.GetAtPath(ThumbPath(scene)) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Sprite;
                ti.spriteImportMode = SpriteImportMode.Single;
                ti.mipmapEnabled = false;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            return r + " (imported as Sprite)";
        }
        return $"  {scene}: not in LevelSelectSetup.Levels";
    }

    /// <summary>Crops an illustration (read from its PNG file) to the 1024 x 440 card shape.</summary>
    private static string ThumbFromArt(LevelInfo level)
    {
        const int w = 1024, h = 440;
        if (!File.Exists(level.ThumbArt)) return $"SKIPPED {level.Scene}: art {level.ThumbArt} not found";
        var src = new Texture2D(2, 2);
        src.LoadImage(File.ReadAllBytes(level.ThumbArt));
        float aspect = (float)src.width / src.height;
        float vSpan = Mathf.Min(1f, aspect * h / w); // fraction of the image height the card shows
        float v0 = Mathf.Clamp(1f - level.ThumbArtCentreY - vSpan * 0.5f, 0f, 1f - vSpan);
        var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Graphics.Blit(src, rt, new Vector2(1f, vSpan), new Vector2(0f, v0));
        var previous = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(ThumbPath(level.Scene), tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(src);
        return $"{ThumbPath(level.Scene)}: cropped from {level.ThumbArt} (centre y {level.ThumbArtCentreY:0.00}; the level's road is built at run time)";
    }

    private static void RenderTo(string path, Vector3 position, Quaternion rotation)
    {
        const int w = 1024, h = 440;
        var go = new GameObject("LevelThumbCamera") { hideFlags = HideFlags.HideAndDontSave };
        var cam = go.AddComponent<Camera>();
        if (Camera.main != null) cam.CopyFrom(Camera.main);
        cam.transform.SetPositionAndRotation(position, rotation);
        cam.fieldOfView = 55f;
        cam.farClipPlane = 400f;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        cam.targetTexture = rt;
        cam.Render();
        var previousActive = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        RenderTexture.active = previousActive;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
    }
}
