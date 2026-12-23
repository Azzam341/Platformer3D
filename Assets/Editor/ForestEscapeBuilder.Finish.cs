using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Finishing touches of the forest (2026-12-24), used by a full rebuild and, on their own, by the menu item below for the
/// level as it stands: water in the ravine after the bats, the rivers' ends closed with rocks, trees and bushes well away
/// from the path, the waterfall pool's water reaching its banks, and no lab alarm at the start.
/// </summary>
public static partial class ForestEscapeBuilder
{
    private const string FinishScenePath = "Assets/Scenes/ForestEscape.unity";
    private const string RavineWaterMeshPath = Folder + "/RavineWater.asset";

    [MenuItem("Platformer3D/Fixes/Forest: River Ends, Ravine Water, No Alarm (saves ForestEscape)")]
    public static void FinishMenu() => Debug.Log(FinishScene());

    public static string FinishScene()
    {
        if (EditorSceneManager.GetActiveScene().isDirty) return "FinishScene: STOP: the open scene has unsaved changes.";
        report = new StringBuilder("ForestEscapeBuilder.FinishScene\n");
        var scene = EditorSceneManager.OpenScene(FinishScenePath, OpenSceneMode.Single);
        Finish();
        // Only the scene as it stands: a rebuild has both of these already.
        ReachPoolBanks();
        const string old = "Beaten robots drop blue energy cells for the blaster";
        const string supplies = "Energy cells are scarce (25 at most): save the blaster for turrets and bats, use fists on walkers. Holding the trigger too long overheats it. Green kits repair you";
        foreach (var prompts in Object.FindObjectsByType<TutorialPrompts>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(prompts);
            var it = so.GetIterator();
            int n = 0;
            while (it.Next(true))
                if (it.propertyType == SerializedPropertyType.String && it.stringValue.StartsWith(old))
                {
                    it.stringValue = supplies;
                    n++;
                }
            so.ApplyModifiedPropertiesWithoutUndo();
            report.AppendLine($"  supplies hint: {n} texts updated");
        }
        EditorSceneManager.MarkSceneDirty(scene);
        report.AppendLine($"  saved={EditorSceneManager.SaveScene(scene)}");
        return report.ToString();
    }

    private static void Finish()
    {
        var alarm = GameObject.Find("Audio")?.transform.Find("Ambience_LabAlarm");
        if (alarm != null) { Object.DestroyImmediate(alarm.gameObject); report.AppendLine("  Audio/Ambience_LabAlarm removed (it wailed on every start and retry); the red lamp stays"); }
        RavineWater();
        RiverEnds();
    }

    private static void RavineWater()
    {
        var parent = GameObject.Find("Water_River1").transform.parent;
        var previous = parent.Find("Water_Ravine");
        if (previous != null) Object.DestroyImmediate(previous.gameObject);
        // Just above the ravine's damage zone, far below the stones; no collider, so jumps and falls stay as they were.
        var mesh = StripMesh("Water_Ravine", new[] { new Vector2(-36f, 244f), new Vector2(0f, 244f), new Vector2(36f, 244f) }, -3.3f, 14.5f);
        AssetDatabase.CreateAsset(mesh, RavineWaterMeshPath);
        var go = new GameObject("Water_Ravine");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PoolWaterMaterialPath);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        report.AppendLine("  Water/Water_Ravine: strip at y -3.3, x -36..36, z 229.5..258.5, PoolWater.mat, no collider");
    }

    private static void ReachPoolBanks()
    {
        var filter = GameObject.Find("Water_WaterfallPool")?.GetComponent<MeshFilter>();
        if (filter == null) return;
        var mesh = filter.sharedMesh;
        var v = mesh.vertices;
        // Rows across the channel: the first and last pair move 10 m further out (3 m -> 13 m past the ends).
        int n = v.Length;
        if (Mathf.Abs(v[0].x - v[n - 1].x) > 55f) { report.AppendLine("  pool water: already reaches its banks"); return; }
        Vector3 first = ((v[0] - v[2] + v[1] - v[3]) * 0.5f).normalized * 10f, last = ((v[n - 1] - v[n - 3] + v[n - 2] - v[n - 4]) * 0.5f).normalized * 10f;
        v[0] += first; v[1] += first; v[n - 1] += last; v[n - 2] += last;
        mesh.vertices = v;
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        report.AppendLine($"  Water_WaterfallPool: 10 m longer at both ends, x {v[0].x:0}..{v[n - 1].x:0}");
    }

    /// <summary>Rocks, trees and bushes across each river where it leaves the valley; all at least 38 m from the path, no colliders.</summary>
    private static void RiverEnds()
    {
        var environment = GameObject.Find("Environment").transform;
        var old = environment.Find("RiverEnds");
        if (old != null) Object.DestroyImmediate(old.gameObject);
        var group = new GameObject("RiverEnds").transform;
        group.SetParent(environment, false);
        GameObject bush = null;
        foreach (Transform t in environment.GetComponentsInChildren<Transform>(true)) if (t.name == "Bush") { bush = t.gameObject; break; }
        float[] along = { -10.5f, -5.2f, 0f, 5.2f, 10.5f }, yaws = { 0f, 25f, -20f, 10f, -15f };
        int rocks = 0, trees = 0, bushes = 0;
        foreach (var (name, x, z) in new[] { ("River1_W", -52f, 101.3f), ("River1_E", 52f, 110.7f), ("River2_W", -52f, 164.1f), ("River2_E", 52f, 155.1f) })
        {
            var end = new GameObject(name).transform;
            end.SetParent(group, false);
            float outward = Mathf.Sign(x);
            for (int i = 0; i < along.Length; i++)
            {
                var rock = Prop(MT + "rock_set_02", end, new Vector3(x + (i % 2 == 1 ? outward * 2.5f : 0f), -3.6f, z + along[i]), yaws[i], 3.4f, "Rock");
                rocks++;
                Bounds box = rock.GetComponentInChildren<Renderer>().bounds;
                // Two rows of trees whose crowns stand well above the rocks.
                Prop(ForestTreePath, end, new Vector3(x + outward * 5f, 0.5f, z + (i - 2) * 4.2f), yaws[i] * 7f, 2.3f + 0.2f * (i % 3), "Tree");
                Prop(ForestTreePath, end, new Vector3(x + outward * 10f, 2.5f, z + (i - 2) * 4.2f + 2f), yaws[i] * 11f, 2.8f, "Tree");
                trees += 2;
                if (bush == null) continue;
                for (int k = 0; k < 2; k++) // on the rock's shoulder, hanging over the front
                {
                    var b = Object.Instantiate(bush, end);
                    b.name = "Bush";
                    b.transform.SetPositionAndRotation(new Vector3(box.center.x - outward * box.extents.x * 0.35f, box.max.y - 0.9f - 0.5f * k, box.center.z + (k * 2 - 1) * 1.6f), Quaternion.Euler(0f, i * 47f + k * 100f, 0f));
                    b.transform.localScale = Vector3.one * (1.7f + 0.3f * k);
                    bushes++;
                }
            }
            // A hill behind them fills the notch in the skyline.
            Mountain(end, new Vector3(x + outward * 24f, -4f, z), 90f * outward, 1.5f, "Hill");
        }
        // The gorges are too deep for trees: a sunk mountain closes each end.
        foreach (var (name, x, z) in new[] { ("Gorge1_E", 74f, 293f), ("Gorge1_W", -74f, 286f), ("Gorge2_E", 74f, 348.5f), ("Gorge2_W", -74f, 356f) })
            Mountain(group, new Vector3(x, -23f, z), 0f, 1.6f, name);
        foreach (float z in new[] { 616f, 620.5f, 625f })
            if (TryGround(41f, z, out Vector3 g, out _)) { Prop(ForestTreePath, group, g - Vector3.up * 0.15f, z * 13f, 1.8f, "HollowTree"); trees++; }
        foreach (var c in group.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        report.AppendLine($"  Environment/RiverEnds: {rocks} rocks, {trees} trees, {bushes} bushes, 4 hills, 4 sunk mountains; no colliders, all beyond |x| 38");
    }
}
