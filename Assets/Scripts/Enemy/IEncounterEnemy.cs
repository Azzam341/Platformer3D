/// <summary>
/// What an <see cref="EncounterController"/> needs from an enemy: power it up when the fight starts and put it back
/// as the level started it when an unfinished fight is reset (player respawn). Implemented by every enemy brain
/// (<see cref="EnemyChaser"/>, <see cref="EnemyBat"/>, <see cref="TurretEnemy"/>).
/// </summary>
public interface IEncounterEnemy
{
    /// <summary>Powers the enemy up. <paramref name="alert"/>: it knows where the player is and attacks at any range.</summary>
    void WakeUp(bool alert = true);

    /// <summary>Back to its spawn point and start state, full health, active.</summary>
    void ResetToSpawn();
}
