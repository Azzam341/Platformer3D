using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EnemyWalker prefab values for the crowd behaviour of 2026-12-14 (patched in place, GUID and scene instances kept):
/// EnemyChaser.stopDistance 0.9 → 1.2 m (a small gap between the robot and the player) and the contact Hitbox moved
/// forward (centre z 0.10 → 0.35) so it still reaches the player from there; separation 2 m between robots.
/// </summary>
public static class EnemyCrowdSetup
{
    private const string WalkerPath = "Assets/Prefabs/EnemyWalker.prefab";

    [MenuItem("Platformer3D/Fixes/Walker Prefab: Stand-off Distance + Hitbox Reach")]
    public static void Menu() => Debug.Log(Apply());

    public static string Apply()
    {
        var sb = new StringBuilder("EnemyCrowdSetup.Apply\n");
        var root = PrefabUtility.LoadPrefabContents(WalkerPath);
        var chaser = root.GetComponent<EnemyChaser>();
        var so = new SerializedObject(chaser);
        float stopBefore = so.FindProperty("stopDistance").floatValue;
        so.FindProperty("stopDistance").floatValue = 1.2f;
        so.FindProperty("separationDistance").floatValue = 2.0f;
        so.FindProperty("separationSpeed").floatValue = 2.5f;
        so.FindProperty("slideOffSpeed").floatValue = 4.5f;
        so.ApplyModifiedPropertiesWithoutUndo();
        sb.AppendLine($"  {WalkerPath} EnemyChaser: stopDistance {stopBefore} -> 1.2, separationDistance 2.0, separationSpeed 2.5, slideOffSpeed 4.5");
        var hitbox = root.transform.Find("Hitbox");
        if (hitbox != null && hitbox.TryGetComponent(out BoxCollider box))
        {
            Vector3 before = box.center;
            box.center = new Vector3(before.x, before.y, 0.35f);
            sb.AppendLine($"  {WalkerPath} Hitbox BoxCollider center {before} -> {box.center} (size {box.size}: reaches 1.10 m ahead of the robot's centre)");
        }
        else sb.AppendLine("  WARNING: Hitbox/BoxCollider not found");
        PrefabUtility.SaveAsPrefabAsset(root, WalkerPath);
        PrefabUtility.UnloadPrefabContents(root);
        return sb.ToString();
    }
}
