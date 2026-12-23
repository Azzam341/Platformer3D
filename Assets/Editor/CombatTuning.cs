using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The combat and ammunition balance (2026-12-24) in one place: melee timing, blaster, energy cells, loot and enemy
/// health. Scenes store their own copies of these values and all levels share one Animator controller, so they are
/// written to every level together: Tools / Combat / Apply combat tuning. ForestEscapeBuilder calls
/// <see cref="ApplyToOpenScene"/> as well, so a rebuild keeps them.
/// </summary>
public static class CombatTuning
{
    private static readonly string[] Levels = { "Assets/Scenes/SciFiFacility.unity", "Assets/Scenes/ForestEscape.unity", "Assets/Scenes/Demo.unity" };
    private const string WalkerPrefab = "Assets/Prefabs/Enemies/EnemyWalker.prefab";

    // One row per attack (punch, uppercut, kick): playback speed, start offset, early chain point, chain point (0 = leave).
    private static readonly (float speed, float offset, float cancel, float chain)[] Melee =
        { (1.5f, -1f, -1f, 0f), (1.5f, -1f, 0.48f, 0f), (1.7f, 0.12f, -1f, 0.6f) };

    [MenuItem("Tools/Combat/Apply combat tuning")]
    public static void ApplyAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Debug.Log(Apply());
    }

    public static string Apply()
    {
        var report = new StringBuilder("Combat tuning\n");
        TuneEnemyPrefabs(report);
        foreach (string path in Levels)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            ApplyToOpenScene(report);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        return report.ToString();
    }

    private static void TuneEnemyPrefabs(StringBuilder report)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var health = prefab != null ? prefab.GetComponent<EnemyHealth>() : null;
            if (health == null) continue;
            var so = new SerializedObject(health);
            if (TuneHealth(so, health))
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(prefab);
                PrefabUtility.SavePrefabAsset(prefab);
            }
            report.AppendLine($"  {path}: health {so.FindProperty("maxHealth").floatValue}, i-frames {so.FindProperty("iFrameDuration").floatValue}");
        }
    }

    /// <summary>Short i-frames (longer ones swallowed two shots out of three); turrets are the tough target the blaster is for.</summary>
    private static bool TuneHealth(SerializedObject so, EnemyHealth health)
    {
        bool changed = false;
        var frames = so.FindProperty("iFrameDuration");
        if (frames.floatValue > 0.1f) { frames.floatValue = 0.1f; changed = true; }
        var max = so.FindProperty("maxHealth");
        if (health.GetComponent<TurretEnemy>() != null && !Mathf.Approximately(max.floatValue, 90f)) { max.floatValue = 90f; changed = true; }
        return changed;
    }

    public static void ApplyToOpenScene(StringBuilder report)
    {
        string scene = SceneManager.GetActiveScene().name;
        foreach (var combo in Object.FindObjectsByType<PlayerMeleeCombo>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(combo);
            so.FindProperty("restartCooldown").floatValue = 0.1f;
            so.FindProperty("pressMemory").floatValue = 0.7f;
            so.FindProperty("maxQueuedPresses").intValue = 2;
            so.FindProperty("inputSpamCooldown").floatValue = 0.04f;
            var attacks = so.FindProperty("attacks");
            for (int i = 0; i < attacks.arraySize && i < Melee.Length; i++)
            {
                var a = attacks.GetArrayElementAtIndex(i);
                a.FindPropertyRelative("playbackSpeed").floatValue = Melee[i].speed;
                if (Melee[i].offset >= 0f) a.FindPropertyRelative("startOffset").floatValue = Melee[i].offset;
                if (Melee[i].cancel >= 0f) a.FindPropertyRelative("chainCancelPoint").floatValue = Melee[i].cancel;
                if (Melee[i].chain > 0f) a.FindPropertyRelative("chainPoint").floatValue = Melee[i].chain;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(combo);
            for (int i = 0; i < combo.AttackCount; i++)
            {
                var a = combo.GetAttack(i);
                float d = a.Duration;
                report.AppendLine($"  {scene} {a.name}: hit {(a.hitStart - a.startOffset) * d:0.00}-{(a.hitEnd - a.startOffset) * d:0.00} s, next {(a.EffectiveChainPoint - a.startOffset) * d:0.00} s, ends {(a.chainPoint - a.startOffset) * d:0.00} s, damage {a.damage}");
            }
        }
        foreach (var gun in Object.FindObjectsByType<PlayerGun>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(gun);
            so.FindProperty("damage").floatValue = 30f;
            so.FindProperty("fireInterval").floatValue = 0.28f;
            so.FindProperty("heatPerShot").floatValue = 0.12f;
            so.FindProperty("maxAmmo").intValue = PlayerGun.AmmoCap;
            so.FindProperty("startAmmo").intValue = 15;
            so.FindProperty("respawnAmmo").intValue = 12;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gun);
            report.AppendLine($"  {scene} blaster: damage 30, every 0.28 s, heat 0.12; cells max {PlayerGun.AmmoCap}, start 15, respawn at least 12");
        }
        foreach (var hud in Object.FindObjectsByType<GunStatusDisplay>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(hud);
            so.FindProperty("lowAmmo").intValue = 5;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hud);
        }
        int drops = 0, caches = 0, enemies = 0;
        foreach (var drop in Object.FindObjectsByType<EnemyLootDrop>(FindObjectsInactive.Include))
        {
            bool turret = drop.GetComponent<TurretEnemy>() != null;
            var so = new SerializedObject(drop);
            so.FindProperty("chance").floatValue = turret ? 0.5f : 0.25f;
            so.FindProperty("count").intValue = 1;
            so.FindProperty("cellsPerPickup").intValue = turret ? 5 : 4;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(drop);
            drops++;
        }
        foreach (var cache in Object.FindObjectsByType<AmmoPickup>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(cache);
            so.FindProperty("cells").intValue = 6;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cache);
            caches++;
        }
        foreach (var health in Object.FindObjectsByType<EnemyHealth>(FindObjectsInactive.Include))
        {
            var so = new SerializedObject(health);
            if (!TuneHealth(so, health)) continue;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(health);
            enemies++;
        }
        report.AppendLine($"  {scene}: {drops} loot drops (25%, 4 cells; turrets 50%, 5 cells), {caches} caches of 6 cells, {enemies} enemies with own health values tuned");
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
    }
}
