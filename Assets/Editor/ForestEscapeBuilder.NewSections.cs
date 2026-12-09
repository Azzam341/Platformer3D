using UnityEditor;
using UnityEngine;

/// <summary>
/// The two sections added when the level was extended (world coordinates):
///   • Waterfall pool (z 373.5..473.5): rafts across a pool under a waterfall while a turret on the far bank covers
///     the second half: turret + moving platforms, both already taught (ridge / gorge bridge, river crossings).
///   • Rock canyon (z 503..583): a high-walled canyon with two walkers and a turret on a ledge: the second two-type
///     fight (after the pine grove's walkers + bat) before the arena, where all three types meet for the first time.
/// </summary>
public static partial class ForestEscapeBuilder
{
    private static void BuildWaterfallPool(Transform environment, Transform platforms, Transform enemies, Transform systems, Transform audio, Encounters e)
    {
        var pool = Group("S10b_WaterfallPool", environment);
        // Pool: banks at 6.5, water 5.0, raft tops 5.9. Gaps edge to edge as reported.
        Pillar(pool, "StartSlab", new Vector3(0f, 6.55f, 408.4f), 2.2f, 3.6f, 140, true);
        Pillar(pool, "SteppingStone_B", new Vector3(0f, 6.5f, 417.6f), 1.6f, 3.5f, 141, false);
        Pillar(pool, "Island_C", new Vector3(0f, 6.6f, 427.6f), 2.2f, 3.6f, 142, true);
        Pillar(pool, "LandingSlab", new Vector3(0f, 6.55f, 433.6f), 2.2f, 3.6f, 143, true);
        Raft(platforms, "Raft_P1_Pool", new Vector3(0f, 5.9f, 413.4f), new Vector2(4.4f, 2.4f), new Vector3(6.5f, 0f, 0f), 2.6f, 1.6f, 0f);
        Raft(platforms, "Raft_P2_Pool_Ferry", new Vector3(0f, 5.9f, 420.8f), new Vector2(2.6f, 2.8f), new Vector3(0f, 0f, 3.0f), 2.4f, 1.4f, 0.5f);
        Prop(MT + "rock_set_02", pool, new Vector3(-0.9f, 6.6f, 428.9f), 30f, 0.8f, "IslandCoverRock", keepCollider: true);
        var mound = new Vector3(-8f, 9.8f, 440f);
        Pillar(pool, "TurretLedge_T4", mound, 1.8f, 5f, 144, true);
        report.AppendLine("  waterfall pool crossing (gaps edge to edge): StartSlab north edge 410.6 → 1.6 m, drop 0.65 → Raft_P1 (waits at x 0, sails 6.5 m east) → 1.4 m, up 0.6 → SteppingStone_B (416.0..419.2) → 0.2 m → " +
                          "Raft_P2 ferry (rides 3.0 m north) → 0.2 m → Island_C (cover rock on its west side) → 1.6 m, level → LandingSlab (431.4..435.8); TurretLedge_T4 (-8, 9.8, 440) on the far bank, 3 m up");
        Waterfall(pool, new Vector3(16.8f, 20f, 422f), new Vector3(15.2f, 5.0f, 422f), 7f);
        var roar = NewAudio(audio, "Ambience_Waterfall", new Vector3(14f, 7f, 422f), "river_loop", 1f, 6f, 48f);
        roar.pitch = 0.72f;
        NewAudio(audio, "Ambience_Pool", new Vector3(0f, 5.5f, 422f), "river_loop", 0.5f, 5f, 26f);

        var g = Group("E10_WaterfallPool", enemies);
        var t4 = Turret(Load(TurretPath), g, "Turret_Pool", mound, new Vector3(0f, 0f, 420f), 17f, 22f, e);
        e.E10 = Encounter(systems, "Encounter10_WaterfallPool", "WATERFALL POOL", "TAKE OUT THE TURRET", new[] { t4 }, false);
        Trigger(systems, "EncounterTrigger10", e.E10, new Vector3(0f, 8.5f, 403.5f), new Vector3(26f, 6f, 3f), e.E7);
    }

    private static void BuildCanyon(Transform environment, Transform enemies, Transform systems, Encounters e)
    {
        var canyon = Group("S11b_RockCanyon", environment);
        foreach (var (x, z, yaw, s, path) in new[]
        {
            (-3f, 527f, 20f, 1.25f, MT + "rock_set_02"), (3.5f, 536f, 110f, 1.25f, MT + "rock_set_02"),
            (2.5f, 545f, 60f, 1.6f, MT + "rock_set_01"), (-2.5f, 556f, 200f, 1.25f, MT + "rock_set_02"),
        })
            Prop(path, canyon, OnGroundWorld(x, z), yaw, s, "CanyonCover", keepCollider: true);
        Log(canyon, "CanyonFallenTrunk", OnGroundWorld(-4.5f, 520f), 70f, 6f, 0.35f, 501, true);
        var mound = new Vector3(4.5f, 12f, 566f);
        Pillar(canyon, "TurretLedge_T5", mound, 1.8f, 6f, 145, true);

        var g = Group("E11_RockCanyon", enemies);
        var walker = Load(WalkerPath);
        var w1 = Walker(walker, g, "Walker_Canyon_W", new Vector3(-2.5f, 0f, 544f), 180f, 2.4f, e);
        var w2 = Walker(walker, g, "Walker_Canyon_E", new Vector3(3f, 0f, 551f), 190f, 2.4f, e);
        var t5 = Turret(Load(TurretPath), g, "Turret_Canyon", mound, new Vector3(0f, 0f, 530f), 16f, 21f, e);
        e.E11 = Encounter(systems, "Encounter11_RockCanyon", "ROCK CANYON", "FIGHT THROUGH THE CANYON", new[] { w1, w2, t5 }, true);
        Trigger(systems, "EncounterTrigger11", e.E11, new Vector3(0f, 10.5f, 517.5f), new Vector3(24f, 6f, 3f), e.E8);
        report.AppendLine("  rock canyon: cover rocks (rock_set_02 x1.25 at (-3,527), (3.5,536), (-2.5,556); rock_set_01 x1.6 at (2.5,545)), a fallen trunk at (-4.5,520), TurretLedge_T5 (4.5, 12, 566) 3.5 m up the east wall");
    }

    /// <summary>Ground under a world (x, z) (terrain and pillars).</summary>
    private static Vector3 OnGroundWorld(float x, float z) => TryGround(x, z, out Vector3 g, out _, true) ? g : new Vector3(x, Height(x, z), z);
}
