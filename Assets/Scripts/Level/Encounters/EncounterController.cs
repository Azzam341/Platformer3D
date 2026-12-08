using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// One locked combat encounter. Holds its own enemies and barriers, so any number of encounters in a scene stay
/// completely independent: finishing one never affects another.
///
/// Flow: Idle → <see cref="StartEncounter"/> (by an <see cref="EncounterTrigger"/>) → Active: barriers raised,
/// enemies woken, objective shown → every assigned enemy dead → short pause so the last death reads →
/// Completed: barriers dissipate, "AREA SECURED". A level reload creates fresh controllers, so a restart resets
/// every encounter.
///
/// Tracking is event-driven (<see cref="Health.Died"/>): each assigned enemy is counted once, duplicate death
/// notifications are ignored, unassigned enemies never count, and a disabled enemy is not counted as defeated.
/// An assigned enemy that is destroyed without dying is counted as defeated (with a warning) so the encounter
/// can't lock forever; that check runs twice a second, only while the encounter is active.
/// </summary>
public class EncounterController : MonoBehaviour
{
    public enum State { Idle, Active, Completed }

    [Tooltip("Shown in logs and below 'AREA SECURED'.")]
    [SerializeField] private string displayName = "Containment Area";
    [Tooltip("Enemies that must be defeated. Only these count.")]
    [SerializeField] private EnemyHealth[] enemies = Array.Empty<EnemyHealth>();
    [Tooltip("Barriers raised when the encounter starts and dissipated when it is complete. " +
             "Barriers that start active (a locked exit) simply stay up until then.")]
    [SerializeField] private EnergyBarrier[] barriers = Array.Empty<EnergyBarrier>();
    [Tooltip("Power up dormant enemies when the encounter starts, and alert them so they hunt the player.")]
    [SerializeField] private bool wakeEnemiesOnStart = true;
    [Tooltip("Seconds between the last enemy dying and the barriers opening.")]
    [SerializeField, Range(0f, 3f)] private float completeDelay = 0.8f;

    [Header("Objective text")]
    [SerializeField] private string objectiveTitle = "ELIMINATE ALL HOSTILES";
    [Tooltip("{0} = number of enemies left.")]
    [SerializeField] private string remainingFormat = "HOSTILES REMAINING: {0}";
    [SerializeField] private string securedTitle = "AREA SECURED";

    [Header("Audio (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip startClip;
    [SerializeField] private AudioClip securedClip;

    [Header("Inspector hooks (optional)")]
    [Tooltip("Runs when the encounter starts.")]
    [SerializeField] private UnityEvent onStarted = new UnityEvent();
    [Tooltip("Runs when the encounter is complete (barriers opening), e.g. to open a door.")]
    [SerializeField] private UnityEvent onCompleted = new UnityEvent();

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Idle;
    [SerializeField, ReadOnly] private int remaining;

    private bool[] defeated = Array.Empty<bool>();
    private Action[] deathHandlers = Array.Empty<Action>();
    private Coroutine watchRoutine;

    public State CurrentState => state;
    public bool IsComplete => state == State.Completed;
    public string DisplayName => displayName;
    public string ObjectiveTitle => objectiveTitle;
    public string SecuredTitle => securedTitle;
    public int Remaining => remaining;
    public int Total => enemies.Length;
    public string RemainingText => string.Format(remainingFormat, remaining);
    /// <summary>Inspector hook raised with <see cref="Completed"/> (exposed for editor tooling).</summary>
    public UnityEvent OnCompletedEvent => onCompleted;
    /// <summary>Inspector hook raised with <see cref="Started"/> (exposed for editor tooling).</summary>
    public UnityEvent OnStartedEvent => onStarted;

    /// <summary>Raised when the encounter starts (barriers raised, enemies awake).</summary>
    public event Action<EncounterController> Started;
    /// <summary>(encounter, remaining) — raised at start and after every assigned enemy's death.</summary>
    public event Action<EncounterController, int> RemainingChanged;
    /// <summary>Raised once, when the barriers start to open.</summary>
    public event Action<EncounterController> Completed;
    /// <summary>Raised when an unfinished encounter is put back to its starting state (player respawn).</summary>
    public event Action<EncounterController> WasReset;

    private void Awake()
    {
        defeated = new bool[enemies.Length];
        deathHandlers = new Action[enemies.Length];
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] == null)
            {
                Debug.LogWarning($"{name}: enemy slot {i} is empty; it counts as defeated.", this);
                defeated[i] = true;
                continue;
            }
            int index = i;
            deathHandlers[i] = () => OnEnemyDied(index);
            enemies[i].Died += deathHandlers[i];
        }
        remaining = CountRemaining();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < enemies.Length; i++)
            if (enemies[i] != null && deathHandlers[i] != null) enemies[i].Died -= deathHandlers[i];
    }

    /// <summary>Starts the encounter. Returns false if it already started or finished.</summary>
    public bool StartEncounter()
    {
        if (state != State.Idle) return false;
        state = State.Active;

        // Enemies killed before the start (unlikely, but possible) are already marked defeated.
        for (int i = 0; i < enemies.Length; i++)
            if (!defeated[i] && enemies[i] != null && enemies[i].IsDead) defeated[i] = true;
        remaining = CountRemaining();

        foreach (var b in barriers) if (b != null) b.Raise();
        if (wakeEnemiesOnStart)
            foreach (var e in enemies)
                if (e != null && e.TryGetComponent(out IEncounterEnemy enemy)) enemy.WakeUp(alert: true);
        Play(startClip);

        Started?.Invoke(this);
        onStarted.Invoke();
        RemainingChanged?.Invoke(this, remaining);

        if (remaining == 0) StartCoroutine(CompleteAfterDelay());
        else watchRoutine = StartCoroutine(WatchForDestroyedEnemies());
        return true;
    }

    /// <summary>
    /// Puts an unfinished encounter back to how the level started it, so it can be fought again from the start:
    /// every assigned enemy back at its spawn point (alive, dormant), barriers in their initial state, and the
    /// encounter idle so its trigger starts it again. A completed encounter is never reset. Returns true if reset.
    /// </summary>
    public bool ResetEncounter()
    {
        if (state == State.Completed) return false;
        StopAllCoroutines();
        watchRoutine = null;
        state = State.Idle;
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] == null) continue; // destroyed: stays counted as defeated
            if (enemies[i].TryGetComponent(out IEncounterEnemy enemy)) enemy.ResetToSpawn();
            else
            {
                enemies[i].gameObject.SetActive(true);
                enemies[i].ResetHealth();
            }
            defeated[i] = false;
        }
        foreach (var b in barriers) if (b != null) b.ResetToInitial();
        remaining = CountRemaining();
        WasReset?.Invoke(this);
        return true;
    }

    private void OnEnemyDied(int index)
    {
        if (defeated[index]) return; // duplicate notification (or a revived enemy dying again)
        defeated[index] = true;
        if (state != State.Active) return; // counted when the encounter starts
        remaining = CountRemaining();
        RemainingChanged?.Invoke(this, remaining);
        if (remaining == 0) StartCoroutine(CompleteAfterDelay());
    }

    private int CountRemaining()
    {
        int count = 0;
        foreach (bool d in defeated) if (!d) count++;
        return count;
    }

    private IEnumerator WatchForDestroyedEnemies()
    {
        var wait = new WaitForSeconds(0.5f);
        while (state == State.Active && remaining > 0)
        {
            yield return wait;
            for (int i = 0; i < enemies.Length; i++)
            {
                if (defeated[i] || enemies[i] != null) continue; // a disabled enemy is not null: not defeated
                Debug.LogWarning($"{name}: enemy {i} was destroyed without dying; counting it as defeated.", this);
                OnEnemyDied(i);
            }
        }
        watchRoutine = null;
    }

    private IEnumerator CompleteAfterDelay()
    {
        if (watchRoutine != null) StopCoroutine(watchRoutine);
        if (completeDelay > 0f) yield return new WaitForSeconds(completeDelay);
        if (state != State.Active) yield break;
        state = State.Completed;
        foreach (var b in barriers) if (b != null) b.Dissipate();
        Play(securedClip);
        Completed?.Invoke(this);
        onCompleted.Invoke();
    }

    private void Play(AudioClip clip)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip);
    }

    private void OnValidate()
    {
        if (string.IsNullOrEmpty(remainingFormat) || !remainingFormat.Contains("{0}")) remainingFormat = "HOSTILES REMAINING: {0}";
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.8f);
        foreach (var e in enemies) if (e != null) Gizmos.DrawLine(transform.position, e.transform.position);
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.8f);
        foreach (var b in barriers) if (b != null) Gizmos.DrawLine(transform.position, b.transform.position);
    }
}
