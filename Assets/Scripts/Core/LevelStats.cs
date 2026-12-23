using UnityEngine;

/// <summary>
/// Collects the results-screen statistics for one attempt at a level: play time, enemies defeated,
/// damage taken and deaths in the run (<see cref="LevelSession.Deaths"/>).
/// Time only advances while the game runs (menus set the time scale to 0) and stops at <see cref="Stop"/>.
/// Enemy counts are read on demand, so no per-enemy events are needed.
/// </summary>
public class LevelStats : MonoBehaviour
{
    [Tooltip("Player health to measure damage on. Found automatically if empty.")]
    [SerializeField] private PlayerHealth playerHealth;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private float elapsedTime;
    [SerializeField, ReadOnly] private float damageTaken;
    [SerializeField, ReadOnly] private bool running = true;

    private EnemyHealth[] enemies = System.Array.Empty<EnemyHealth>();
    private float lastKnownHealth;

    public float ElapsedTime => elapsedTime;
    public float DamageTaken => damageTaken;
    public int Deaths => LevelSession.Deaths;
    public int EnemiesTotal => enemies.Length;

    /// <summary>Enemies that were alive when the level started and have died since (destroyed counts as defeated).</summary>
    public int EnemiesDefeated
    {
        get
        {
            int count = 0;
            foreach (var e in enemies) if (e == null || e.IsDead) count++;
            return count;
        }
    }

    public int EnemiesRemaining => EnemiesTotal - EnemiesDefeated;

    private void Awake()
    {
        if (playerHealth == null) playerHealth = FindAnyObjectByType<PlayerHealth>();
    }

    private void OnEnable()
    {
        if (playerHealth == null) return;
        playerHealth.Damaged += OnPlayerDamaged;
        playerHealth.Healed += OnPlayerHealed;
        playerHealth.Restored += OnPlayerRestored;
    }

    private void OnDisable()
    {
        if (playerHealth == null) return;
        playerHealth.Damaged -= OnPlayerDamaged;
        playerHealth.Healed -= OnPlayerHealed;
        playerHealth.Restored -= OnPlayerRestored;
    }

    private void Start()
    {
        // Start runs after every Awake, so all enemies and the player's health are initialised.
        enemies = FindObjectsByType<EnemyHealth>(FindObjectsInactive.Exclude);
        if (playerHealth != null) lastKnownHealth = playerHealth.CurrentHealth;
    }

    private void Update()
    {
        if (running) elapsedTime += Time.deltaTime;
    }

    /// <summary>
    /// Defeated enemies counted by the level itself (the chase spawns its enemies as it goes, so there is no total), or
    /// -1 to use the enemies placed in the scene.
    /// </summary>
    public int CountedDefeated { get; private set; } = -1;
    public void SetEnemiesDefeated(int count) => CountedDefeated = count;

    /// <summary>Adds time already ridden before a checkpoint this run resumed from.</summary>
    public void AddTime(float seconds) => elapsedTime += Mathf.Max(0f, seconds);

    /// <summary>Adds damage already taken before a checkpoint this run resumed from.</summary>
    public void AddDamage(float amount) => damageTaken += Mathf.Max(0f, amount);

    /// <summary>Freezes the timer (level complete, or a story intro before gameplay).</summary>
    public void Stop() => running = false;

    /// <summary>Starts the timer again after <see cref="Stop"/> (a story intro has handed control to the player).</summary>
    public void Resume() => running = true;

    // Measured from the health change, so a lethal hit counts only the health that was actually left.
    private void OnPlayerDamaged(DamageInfo info, float healthAfter)
    {
        damageTaken += Mathf.Max(0f, lastKnownHealth - healthAfter);
        lastKnownHealth = healthAfter;
    }

    private void OnPlayerHealed(float amount, float healthAfter) => lastKnownHealth = healthAfter;
    private void OnPlayerRestored() => lastKnownHealth = playerHealth.CurrentHealth; // respawned at full health

    /// <summary>Formats seconds as m:ss.t (for example 2:05.3).</summary>
    public static string FormatTime(float seconds)
    {
        // Work in whole tenths so rounding can never produce "1:60.0".
        int tenths = Mathf.FloorToInt(Mathf.Max(0f, seconds) * 10f);
        int minutes = tenths / 600;
        int secs = tenths % 600 / 10;
        return $"{minutes}:{secs:00}.{tenths % 10}";
    }
}
