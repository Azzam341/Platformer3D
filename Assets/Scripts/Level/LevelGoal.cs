using UnityEngine;

/// <summary>
/// End-of-level trigger. When the player enters it, the level is completed through
/// <see cref="GameStateManager.CompleteLevel"/> and the results screen opens.
/// Optionally the goal stays locked until every enemy that was in the level at the start is defeated.
/// A child visual (the beacon) spins and bobs so the goal is easy to spot; it runs on scaled time, so
/// it stops with the game when a menu opens.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class LevelGoal : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private GameStateManager gameState;
    [Tooltip("Only complete the level once every enemy is defeated. Off: the goal always works.")]
    [SerializeField] private bool requireAllEnemiesDefeated = false;
    [Tooltip("Encounters that must be complete before the goal works. Empty = no requirement.")]
    [SerializeField] private EncounterController[] requiredEncounters = System.Array.Empty<EncounterController>();

    [Header("Locked feedback (optional)")]
    [Tooltip("Shows a message when the player reaches the goal too early.")]
    [SerializeField] private ObjectiveDisplay feedback;
    [SerializeField] private string lockedTitle = "EXIT LOCKED";
    [SerializeField] private string lockedSubtitle = "Secure every area first";
    [SerializeField, Range(0.5f, 10f)] private float lockedMessageDuration = 2.5f;

    [Header("Beacon visual (optional)")]
    [SerializeField] private Transform beacon;
    [Tooltip("Degrees per second around the vertical axis.")]
    [SerializeField, Range(0f, 360f)] private float spinSpeed = 90f;
    [Tooltip("Height of the up-and-down bob in metres.")]
    [SerializeField, Range(0f, 1f)] private float bobHeight = 0.15f;
    [Tooltip("Bob cycles per second.")]
    [SerializeField, Range(0f, 3f)] private float bobFrequency = 0.6f;

    private Vector3 beaconBasePosition;
    private float bobTime;
    private bool lockedMessageShown;

    /// <summary>True when every required encounter (and, if enabled, every enemy) is done.</summary>
    public bool IsUnlocked
    {
        get
        {
            foreach (var e in requiredEncounters) if (e != null && !e.IsComplete) return false;
            if (requireAllEnemiesDefeated && gameState != null && gameState.Stats != null && gameState.Stats.EnemiesRemaining > 0)
                return false;
            return true;
        }
    }

    private void Awake()
    {
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
        if (beacon != null) beaconBasePosition = beacon.localPosition;

        var col = GetComponent<BoxCollider>();
        if (!col.isTrigger)
        {
            Debug.LogWarning($"{name}: LevelGoal collider must be a trigger; fixing at runtime.", this);
            col.isTrigger = true;
        }
    }

    private void Update()
    {
        if (beacon == null) return;
        float dt = Time.deltaTime;
        bobTime += dt;
        beacon.Rotate(0f, spinSpeed * dt, 0f, Space.World);
        beacon.localPosition = beaconBasePosition + Vector3.up * (Mathf.Sin(bobTime * bobFrequency * Mathf.PI * 2f) * bobHeight);
    }

    private void OnTriggerEnter(Collider other) => TryComplete(other);
    // Stay as well as Enter: if the goal was locked on entry, standing in it after the last kill still counts.
    private void OnTriggerStay(Collider other) => TryComplete(other);

    private void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other)) lockedMessageShown = false; // show the locked message again on the next visit
    }

    private void TryComplete(Collider other)
    {
        if (gameState == null || gameState.State != GameState.Playing) return;
        if (!IsPlayer(other)) return;
        if (!IsUnlocked)
        {
            if (!lockedMessageShown && feedback != null) feedback.ShowTimed(lockedTitle, lockedSubtitle, lockedMessageDuration);
            lockedMessageShown = true;
            return;
        }
        gameState.CompleteLevel();
    }

    private static bool IsPlayer(Collider other) => other.CompareTag("Player") || other.transform.root.CompareTag("Player");

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
