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
///
/// 2026-12-24, second menu item (own step, leaves pillars and pickups alone): closes the open recesses of the
/// Wall_Up_01_Long walls with invisible colliders (they have no floor: the player could walk in and fall out of the level)
/// and lets the WorldSafetyNet return the player to the current checkpoint. SciFiFacilityBuilder calls the same two
/// methods, so a lab rebuild keeps both.
///
/// 2026-12-24, owner: walkers could go inside the raised platforms. Those standing on a floor were open tables with a 1 cm
/// thick top collider, so <see cref="SolidPlatforms"/> closes them into solid blocks (also called by SciFiFacilityBuilder).
/// More health pickups as well, so there is one about every 15-30 m from room 2 on.
///
/// 2026-12-24, owner: <see cref="ShortenLab"/> keeps the tutorial rooms 1-4 and exactly two practice rooms (5 and 7, both
/// raised platforms with pits and walkers) and removes the two locked arenas (6 and 8); what follows moves up, so the lab
/// ends at z 270 instead of 356. SciFiFacilityBuilder still builds all eight rooms: after a rebuild run this again.
/// <see cref="SolidPipes"/> gives the wall pipes colliders, and the platform faces of SolidPlatforms now end below the
/// deck (their caps lay exactly in the deck's plane and flickered).
/// </summary>
public static class LabFixes
{
    public const string LabPath = "Assets/Scenes/SciFiFacility.unity";

    /// <summary>Health pickup spots (x, z): the floor height is found by a ray from above.</summary>
    private static readonly (string name, float x, float z)[] HealthSpots =
    {
        ("Health_Room2_Exit", -12f, 67f),
        ("Health_Room3_Exit", -12f, 101f),
        ("Health_Room4_Exit", 12f, 133f),
        ("Health_Room5_Start", -12f, 151f),
        ("Health_Room5_North", -12f, 176f),
        ("Health_Room6_Start", -12f, 197f),
        ("Health_Room6_Island", 12f, 214f),
        ("Health_Room6_Exit", 12f, 233f),
        ("Health_Escape", -11f, 252f),
    };

    /// <summary>Raised platforms that stand on a floor (not over a pit): name and the height of that floor.</summary>
    private static readonly (string name, float floor)[] FloorPlatforms =
    {
        ("R5_RaisedBlock_W", 0f), ("R5_RaisedBlock_E", 0f), ("R7_Island_Block", 3f), ("R8_Platform_W", 0f), ("R8_Platform_E", 0f),
    };

    [MenuItem("Platformer3D/Fixes/Lab: Solid Pillars + Platforms + Health Pickups (saves SciFiFacility)")]
    public static void Menu() => Debug.Log(Apply());

    public static string Apply()
    {
        var sb = new StringBuilder("LabFixes.Apply\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previous = active.path;
        var scene = active.path == LabPath ? active : EditorSceneManager.OpenScene(LabPath, OpenSceneMode.Single);
        sb.Append(SolidPillars());
        sb.Append(SolidPlatforms());
        sb.Append(PlaceHealthPickups());
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        sb.AppendLine($"  saved={saved}");
        if (!string.IsNullOrEmpty(previous) && previous != LabPath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    [MenuItem("Platformer3D/Fixes/Lab: Close Wall Recesses + Safety Net (saves SciFiFacility)")]
    public static void RecessMenu() => Debug.Log(ApplyRecesses());

    public static string ApplyRecesses()
    {
        var sb = new StringBuilder("LabFixes.ApplyRecesses\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        string previous = active.path;
        var scene = active.path == LabPath ? active : EditorSceneManager.OpenScene(LabPath, OpenSceneMode.Single);
        sb.Append(CloseWallRecesses());
        sb.Append(SafetyNetToCheckpoint());
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        sb.AppendLine($"  saved={saved}");
        if (!string.IsNullOrEmpty(previous) && previous != LabPath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return sb.ToString();
    }

    /// <summary>
    /// Fills the recess of every Wall_Up_01_Long in the open scene (local x -1.5..0, y 0..4, z 0..6; x 0 = the wall line)
    /// with an invisible BoxCollider. The group is rebuilt on every run.
    /// </summary>
    public static string CloseWallRecesses()
    {
        const string wall = "Wall_Up_01_Long", groupName = "WallRecessBlockers";
        var sb = new StringBuilder();
        var environment = GameObject.Find("Environment");
        if (environment == null) return "  STOP recesses: no 'Environment' root in the open scene\n";
        var old = environment.transform.Find(groupName);
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var group = new GameObject(groupName).transform;
        group.SetParent(environment.transform, false);
        int count = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            if (!t.name.StartsWith(wall) || t.parent != null && t.parent.name.StartsWith(wall)) continue;
            var go = new GameObject($"RecessBlocker_{++count:00}");
            go.transform.SetParent(group, false);
            go.transform.SetPositionAndRotation(t.position, t.rotation);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(-0.75f, 2f, 3f);
            box.size = new Vector3(1.5f, 4f, 6f);
            sb.AppendLine($"    {go.name}: {Path(t)} at {t.position} yaw {t.eulerAngles.y:0}");
        }
        return $"  wall recesses: {count} BoxColliders under Environment/{groupName}\n" + sb;
    }

    /// <summary>The level-wide safety net returns the player to the current checkpoint, not to the level start.</summary>
    public static string SafetyNetToCheckpoint()
    {
        var net = GameObject.Find("WorldSafetyNet");
        if (net == null || !net.TryGetComponent(out FallRecoveryZone zone)) return "  STOP safety net: no WorldSafetyNet in the open scene\n";
        var so = new SerializedObject(zone);
        so.FindProperty("preferCheckpoint").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        return "  WorldSafetyNet: preferCheckpoint = true\n";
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

    /// <summary>
    /// Closes each of <see cref="FloorPlatforms"/> into a solid block: the kit's wall faces (as under room 7's island) on all
    /// four sides, and one BoxCollider from the floor to the top. The groups are rebuilt on every run.
    /// </summary>
    public static string SolidPlatforms()
    {
        const string facePath = "Assets/Creepy_Cat/3D Scifi Kit Starter Kit_HD/Prefabs/Walls/Wall_Cube_01_Long.prefab";
        const float size = 4f, inset = 0.03f; // faces just inside the platform's rim
        var facePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(facePath);
        if (facePrefab == null) return $"  STOP platforms: {facePath} is missing\n";
        var sb = new StringBuilder();
        int count = 0;
        foreach (var (name, floor) in FloorPlatforms)
        {
            var platform = GameObject.Find(name);
            if (platform == null) { sb.AppendLine($"    SKIPPED {name}: not in the open scene"); continue; }
            var parent = platform.transform.parent;
            var old = parent.Find(name + "_Solid");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            Vector3 corner = platform.transform.position; // south-west corner at the top
            float height = corner.y - floor;
            var block = new GameObject(name + "_Solid").transform;
            block.SetParent(parent, false);
            block.position = new Vector3(corner.x, floor, corner.z);
            var box = block.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(size / 2f, height / 2f, size / 2f);
            box.size = new Vector3(size, height, size);

            float a = inset, b = size - inset;
            // The wall piece has a cap: 6 cm lower it stays hidden behind the deck's rim instead of fighting with the deck.
            var scale = new Vector3(1f, (height - 0.06f) / 4f, (b - a) / 6f);
            Face("Face_S", new Vector3(a, 0f, a), 90f);
            Face("Face_N", new Vector3(b, 0f, b), 270f);
            Face("Face_W", new Vector3(a, 0f, b), 180f);
            Face("Face_E", new Vector3(b, 0f, a), 0f);
            foreach (var t in block.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            count++;
            sb.AppendLine($"    {Path(block)} at {block.position}: BoxCollider {box.size}, 4 faces Wall_Cube_01_Long scale {scale}");

            void Face(string faceName, Vector3 local, float yaw)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(facePrefab, block);
                go.name = faceName;
                go.transform.SetLocalPositionAndRotation(local, Quaternion.Euler(0f, yaw, 0f));
                go.transform.localScale = scale;
            }
        }
        return $"  solid platforms: {count} of {FloorPlatforms.Length}\n" + sb;
    }

    /// <summary>One BoxCollider per wall pipe group (they had none), reaching to the wall so nobody slips behind.</summary>
    public static string SolidPipes()
    {
        int count = 0;
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
        {
            bool west = t.name == "ServicePipes_W", east = t.name == "ServicePipes_E";
            if (!west && !east) continue;
            if (!t.TryGetComponent(out BoxCollider box)) box = t.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = false;
            box.center = west ? new Vector3(-0.035f, 2f, 0.1f) : new Vector3(-0.04f, 2f, 0f);
            box.size = west ? new Vector3(0.83f, 4f, 1.46f) : new Vector3(0.82f, 4f, 1.67f);
            count++;
        }
        return $"  solid pipes: {count} BoxColliders on ServicePipes_W / _E\n";
    }

    [MenuItem("Platformer3D/Fixes/Lab: Shorten to Tutorial + 2 Practice Rooms (saves SciFiFacility)")]
    public static void ShortenMenu() => Debug.Log(ApplyShorten());

    public static string ApplyShorten()
    {
        var sb = new StringBuilder("LabFixes.ApplyShorten\n");
        var active = EditorSceneManager.GetActiveScene();
        if (active.isDirty) return sb.Append("  STOP: the open scene has unsaved changes.").ToString();
        var scene = active.path == LabPath ? active : EditorSceneManager.OpenScene(LabPath, OpenSceneMode.Single);
        sb.Append(ShortenLab());
        sb.Append(SolidPlatforms());
        sb.Append(SolidPipes());
        sb.Append(CloseWallRecesses());
        sb.Append(PlaceHealthPickups());
        EditorSceneManager.MarkSceneDirty(scene);
        sb.AppendLine($"  saved={EditorSceneManager.SaveScene(scene)}");
        return sb.ToString();
    }

    /// <summary>
    /// Removes rooms 6 and 8 with everything in them (z 192.5-232 and 285-330) and moves room 7 up by 40 m and the escape
    /// room by 86 m. Objects are sorted by where they stand, so nothing of the old rooms is left behind.
    /// </summary>
    public static string ShortenLab()
    {
        var environment = GameObject.Find("Environment");
        if (environment == null || environment.transform.Find("Room6_LockedArena01") == null) return "  shorten: rooms 6 and 8 are already gone\n";
        var sb = new StringBuilder();
        var remove = new System.Collections.Generic.List<GameObject>();
        int moved = 0;

        void Shift(Transform t, float by) { t.position += new Vector3(0f, 0f, by); moved++; }
        void ByName(Transform parent, string name, float? shift)
        {
            var t = parent.Find(name);
            if (t == null) { sb.AppendLine($"    CHECK: {parent.name}/{name} not found"); return; }
            if (shift.HasValue) Shift(t, shift.Value); else remove.Add(t.gameObject);
        }
        void ByPlace(Transform parent)
        {
            foreach (Transform t in parent)
            {
                float z = CentreZ(t);
                if (z >= 192.5f && z < 232f || z >= 285f && z < 330f) remove.Add(t.gameObject);
                else if (z >= 232f && z < 285f) Shift(t, -40f);
                else if (z >= 330f) Shift(t, -86f);
            }
        }

        var env = environment.transform;
        ByName(env, "Room6_LockedArena01", null);
        ByName(env, "Room8_LockedArena02", null);
        ByName(env, "Room7_TraversalCombat", -40f);
        ByName(env, "FinalRoom_Escape", -86f);
        ByPlace(env.Find("Corridors"));
        var enemies = GameObject.Find("Enemies").transform;
        ByName(enemies, "Room6", null);
        ByName(enemies, "Room8", null);
        ByName(enemies, "Room7", -40f);
        var systems = GameObject.Find("EncounterSystems").transform;
        ByName(systems, "Encounter06_LockedArena01", null);
        ByName(systems, "Encounter08_LockedArena02", null);
        ByPlace(systems);
        ByPlace(GameObject.Find("EnergyBarriers").transform);
        var triggers = GameObject.Find("LevelTriggers").transform;
        ByName(triggers.Find("RoomCheckpoints"), "Checkpoint_06_ZONE_6", null);
        ByName(triggers.Find("RoomCheckpoints"), "Checkpoint_08_ZONE_8", null);
        ByName(triggers.Find("RoomCheckpoints"), "Checkpoint_07_ZONE_7", -40f);
        ByName(triggers.Find("RoomCheckpoints"), "Checkpoint_09_EXIT", -86f);
        foreach (Transform t in triggers.Find("FallRecoveryTriggers"))
            if (t.name.StartsWith("Room7")) Shift(t, -40f);
        ByPlace(triggers.Find("FallHazardMarkers"));
        ByPlace(GameObject.Find("Lighting").transform);

        foreach (var go in remove) if (go != null) Object.DestroyImmediate(go);

        // References: the exit and the objective only wait for the fights that are left.
        foreach (var b in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
        {
            if (!(b is EscapeEnding || b is ObjectiveDisplay)) continue;
            var so = new SerializedObject(b);
            var list = so.FindProperty(b is EscapeEnding ? "requiredEncounters" : "encounters");
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                var item = list.GetArrayElementAtIndex(i);
                if (item.objectReferenceValue != null) continue;
                list.DeleteArrayElementAtIndex(i);
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine($"    {b.GetType().Name}: {list.arraySize} encounters");
        }
        Renumber("Checkpoint_07_ZONE_7", "Checkpoint_06_ZONE_6", 6, "ZONE 6");
        Renumber("Checkpoint_09_EXIT", "Checkpoint_07_EXIT", 7, null);
        env.Find("Room7_TraversalCombat").name = "Room6_TraversalCombat";
        enemies.Find("Room7").name = "Room6";
        var trigger = systems.Find("EncounterTrigger07");
        if (trigger != null) trigger.name = "EncounterTrigger06";
        systems.Find("Encounter07_TraversalCombat").name = "Encounter06_TraversalCombat";
        sb.AppendLine(SciFiFacilityBuilder.ReplaceZoneNumber(env.Find("Room6_TraversalCombat"), 7, 6));
        return $"  shorten: {remove.Count} objects removed (rooms 6 and 8), {moved} moved up\n" + sb;

        void Renumber(string from, string to, int order, string label)
        {
            var t = triggers.Find("RoomCheckpoints").Find(from);
            var so = new SerializedObject(t.GetComponent<RoomCheckpoint>());
            so.FindProperty("order").intValue = order;
            if (label != null) so.FindProperty("roomName").stringValue = label;
            so.ApplyModifiedPropertiesWithoutUndo();
            t.name = to;
        }
    }

    /// <summary>Where an object stands along the lab: the centre of what it shows, or its pivot.</summary>
    private static float CentreZ(Transform t)
    {
        var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
        if (renderers.Length == 0) return t.position.z;
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b.center.z;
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
