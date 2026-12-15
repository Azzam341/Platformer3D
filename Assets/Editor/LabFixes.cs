using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// SciFiFacility (the lab) fixes asked for by the owner on 2026-12-14. The lab layout stays as built; this only:
///   1. makes the two-storey pillars in rooms 6 and 8 solid: the kit's Wall_Cube_01_Round piece is a quarter-round
///      column whose own colliders cover only its curved face, so the player and the walkers passed through its two
///      flat sides. Each pillar piece gets a convex MeshCollider of its own mesh (exactly the visible shape);
///   2. places health pickups (repair kits) after the fights: room 4's exit, room 5, both locked arenas (corners, so
///      they can be grabbed mid-fight), room 7's exit, and the escape room. The lab has no blaster, so no
///      energy cells here.
/// Re-runnable: the Pickups group is rebuilt and colliders are only added once. Saves the scene.
/// A lab rebuild with SciFiFacilityBuilder keeps the solid pillars (its Pillar() adds the same collider) but drops
/// the pickups: run this again afterwards.
/// </summary>
public static class LabFixes
{
    public const string LabPath = "Assets/Scenes/SciFiFacility.unity";

    /// <summary>Health pickup spots (x, z): the floor height is found by a ray from above.</summary>
    private static readonly (string name, float x, float z)[] HealthSpots =
    {
        ("Health_Room4_Exit", 12f, 133f),
        ("Health_Room5_North", -12f, 176f),
        ("Health_Arena1_SW", -14f, 200f),
        ("Health_Arena1_NE", 12f, 221f),
        ("Health_Room7_Exit", 12f, 273f),
        ("Health_Arena2_SW", -18f, 289f),
        ("Health_Arena2_NE", 18f, 319f),
        ("Health_Escape", -11f, 338f),
    };

    [MenuItem("Platformer3D/Fixes/Lab: Solid Pillars + Health Pickups (saves SciFiFacility)")]
    public static void Menu() => Debug.Log(Apply());

    public static string Apply()
    {
        var sb = new StringBuilder("LabFixes.Apply\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previous = active.path;
        var scene = active.path == LabPath ? active : EditorSceneManager.OpenScene(LabPath, OpenSceneMode.Single);
        sb.Append(SolidPillars());
        sb.Append(PlaceHealthPickups());
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        sb.AppendLine($"  saved={saved}");
        if (!string.IsNullOrEmpty(previous) && previous != LabPath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    /// <summary>Adds a convex MeshCollider (its own mesh) to every Pillar_* piece in the open scene.</summary>
    public static string SolidPillars()
    {
        var sb = new StringBuilder();
        int added = 0, pieces = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (!t.name.StartsWith("Pillar_")) continue;
            foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.GetComponent<MeshRenderer>() == null) continue;
                pieces++;
                if (!mf.TryGetComponent(out MeshCollider mc)) { mc = mf.gameObject.AddComponent<MeshCollider>(); added++; }
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = true;
                mc.isTrigger = false;
                sb.AppendLine($"    {Path(mf.transform)}: convex MeshCollider ({mf.sharedMesh.name}), bounds {mc.bounds.center} size {mc.bounds.size}");
            }
        }
        return $"  solid pillars: {pieces} pillar pieces, {added} MeshColliders added (convex, own mesh; the kit's thin colliders on the curved face kept)\n" + sb;
    }

    public static string PlaceHealthPickups()
    {
        var sb = new StringBuilder();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PickupPrefabBuilder.HealthPath);
        if (prefab == null) return "  STOP pickups: build the pickup prefabs first (Platformer3D/Pickups/Build Pickup Prefabs)\n";
        var old = GameObject.Find("Pickups");
        if (old != null) Object.DestroyImmediate(old);
        var group = new GameObject("Pickups").transform;
        int placed = 0;
        foreach (var (name, x, z) in HealthSpots)
        {
            if (!FloorAt(x, z, out Vector3 floor, out string on))
            {
                sb.AppendLine($"    SKIPPED {name}: no floor under ({x}, {z})");
                continue;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
            go.name = name;
            go.transform.SetPositionAndRotation(floor + Vector3.up * 0.55f, Quaternion.identity);
            placed++;
            sb.AppendLine($"    {name} at {go.transform.position} (on {on})");
        }
        return $"  health pickups: {placed} HealthPickup prefab instances under the new root 'Pickups' (35% of max health each)\n" + sb;
    }

    /// <summary>Highest kit floor tile under (x, z) below 7.5 m (under the ceiling).</summary>
    private static bool FloorAt(float x, float z, out Vector3 point, out string on)
    {
        point = default;
        on = "";
        Physics.SyncTransforms();
        foreach (var h in Physics.RaycastAll(new Vector3(x, 7.5f, z), Vector3.down, 20f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.normal.y < 0.9f || h.collider is CharacterController) continue;
            if (!Path(h.collider.transform).Contains("Floor")) continue; // floor tiles only (not wall tops, portholes, crates)
            if (point == default || h.point.y > point.y) { point = h.point; on = Path(h.collider.transform); }
        }
        return point != default;
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }
}
