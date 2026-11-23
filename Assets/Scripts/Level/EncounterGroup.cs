using UnityEngine;

/// <summary>
/// Groups the enemy slots of one encounter. The child GameObjects are the slots (prefab instances); in Awake the
/// first <see cref="activeCount"/> children stay active and the rest are deactivated, so the number of enemies
/// can be tuned in the Inspector without deleting anything. Runs before the enemies' own Awake, so an inactive
/// slot never initialises. Contains no gameplay logic; it also draws Scene-view gizmos (arena, entrance and the
/// detection rings of each slot).
/// </summary>
[DefaultExecutionOrder(-100)]
public class EncounterGroup : MonoBehaviour
{
    [Header("Enemies")]
    [Tooltip("How many child slots are active when the level starts (the first N). Extra slots stay in the scene, disabled.")]
    [SerializeField, Min(0)] private int activeCount = 2;

    [Header("Gizmos (reference only)")]
    [Tooltip("Arena centre marker (Encounter_xx/ArenaMarker).")]
    [SerializeField] private Transform arenaCentre;
    [Tooltip("Arena radius in metres.")]
    [SerializeField, Min(0f)] private float arenaRadius = 15f;
    [Tooltip("Arena entrance marker (Encounter_xx/Entrance).")]
    [SerializeField] private Transform entrance;
    [Tooltip("Walker detection range drawn around walker slots (matches EnemyChaser default).")]
    [SerializeField, Min(0f)] private float walkerDetection = 15f;
    [Tooltip("Swooper detection range drawn around swooper slots (matches the Swooper prefab).")]
    [SerializeField, Min(0f)] private float swooperDetection = 16f;

    /// <summary>Number of slots that start active.</summary>
    public int ActiveCount => Mathf.Min(activeCount, transform.childCount);
    /// <summary>Total number of slots.</summary>
    public int SlotCount => transform.childCount;

    private void Awake()
    {
        Apply();
    }

    /// <summary>Activates the first <see cref="activeCount"/> children and deactivates the others.</summary>
    public void Apply()
    {
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject slot = transform.GetChild(i).gameObject;
            bool on = i < activeCount;
            if (slot.activeSelf != on) slot.SetActive(on);
        }
    }

    private void OnValidate()
    {
        activeCount = Mathf.Max(0, activeCount);
    }

    private void OnDrawGizmosSelected()
    {
        if (arenaCentre != null)
        {
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            DrawCircle(arenaCentre.position, arenaRadius);
            Gizmos.DrawWireSphere(arenaCentre.position, 0.5f);
        }
        if (entrance != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(entrance.position, 0.8f);
            if (arenaCentre != null) Gizmos.DrawLine(entrance.position, arenaCentre.position);
        }

        for (int i = 0; i < transform.childCount; i++)
        {
            Transform slot = transform.GetChild(i);
            bool on = i < activeCount;
            bool swooper = slot.name.Contains("Swooper");
            float range = swooper ? swooperDetection : walkerDetection;
            Color c = swooper ? new Color(0.8f, 0.4f, 1f) : new Color(1f, 0.55f, 0.1f);
            c.a = on ? 0.9f : 0.25f;
            Gizmos.color = c;
            DrawCircle(slot.position, range);
            Gizmos.DrawWireSphere(slot.position, 0.6f);
        }
    }

    private static void DrawCircle(Vector3 centre, float radius)
    {
        const int steps = 48;
        Vector3 prev = centre + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
