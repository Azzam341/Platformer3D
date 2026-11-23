using UnityEngine;

/// <summary>
/// Shared base for level hazards (spikes, falling rocks, rotating sweeper). Handles the common rules:
/// <list type="bullet">
/// <item>The player is found once in <see cref="Start"/> (never in Update) and the hazard only cycles while the
/// player is inside <see cref="ActivationRange"/>. A hazard always starts idle, so there is no hidden desync
/// or surprise first hit.</item>
/// <item>Damage always goes through a <see cref="DamageSource"/> (target tag "Player", so enemies are unaffected).
/// Hazards never enable or disable the DamageSource component itself; they switch the hazard's trigger collider.</item>
/// <item>Optional warning and impact sounds through one small 3D AudioSource.</item>
/// </list>
/// </summary>
public abstract class HazardBase : MonoBehaviour
{
    [Header("Activation")]
    [Tooltip("The hazard only runs a new cycle while the player is closer than this (m, horizontal).")]
    [SerializeField, Min(1f)] private float activationRange = 40f;
    [Tooltip("Seconds this hazard's cycle is shifted, so neighbouring hazards do not strike together.")]
    [SerializeField, Min(0f)] private float phaseOffset = 0f;
    [Tooltip("Tag of the player (the player is looked up once at Start).")]
    [SerializeField] private string playerTag = "Player";

    [Header("Audio")]
    [Tooltip("3D AudioSource for warning and impact sounds. Optional; the hazard is silent without it.")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("Master volume of this hazard's sounds.")]
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.7f;

    /// <summary>Distance (m, horizontal) inside which the hazard cycles.</summary>
    public float ActivationRange => activationRange;
    /// <summary>Cycle shift in seconds.</summary>
    public float PhaseOffset => phaseOffset;
    /// <summary>Player transform, resolved once in Start (null if there is no player).</summary>
    protected Transform Player { get; private set; }
    /// <summary>True while the player is within <see cref="ActivationRange"/>. Refreshed by <see cref="TickRange"/>.</summary>
    protected bool PlayerInRange { get; private set; }

    protected virtual void Awake()
    {
        if (audioSource == null) TryGetComponent(out audioSource);
    }

    protected virtual void Start()
    {
        ResolvePlayer();
    }

    private void ResolvePlayer()
    {
        PlayerHealth health = FindAnyObjectByType<PlayerHealth>();
        if (health != null)
        {
            Player = health.transform;
            return;
        }

        if (string.IsNullOrEmpty(playerTag)) return;
        try
        {
            GameObject tagged = GameObject.FindWithTag(playerTag);
            if (tagged != null) Player = tagged.transform;
        }
        catch (UnityException)
        {
            // Tag is not defined in the project: leave the hazard dormant.
        }
    }

    /// <summary>Refreshes <see cref="PlayerInRange"/> from the cached player. Call once per frame.</summary>
    protected void TickRange()
    {
        if (Player == null)
        {
            PlayerInRange = false;
            return;
        }
        Vector3 d = Player.position - transform.position;
        d.y = 0f;
        PlayerInRange = d.sqrMagnitude <= activationRange * activationRange;
    }

    /// <summary>Plays a one-shot on the hazard's AudioSource. Safe with a null clip or without a source.</summary>
    protected void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || audioSource == null) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, volume * sfxVolume);
    }

    /// <summary>Editor helper: pushes damage, knockback and contact interval into the DamageSource's serialized fields.</summary>
    protected static void EditorSyncDamageSource(DamageSource source, float damage, float knockback, float contactInterval)
    {
#if UNITY_EDITOR
        if (source == null || Application.isPlaying) return;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (source == null) return;
            var so = new UnityEditor.SerializedObject(source);
            SetFloat(so, "damage", damage);
            SetFloat(so, "knockback", knockback);
            if (contactInterval > 0f) SetFloat(so, "contactInterval", contactInterval);
            so.ApplyModifiedProperties();
        };
#endif
    }

#if UNITY_EDITOR
    private static void SetFloat(UnityEditor.SerializedObject so, string name, float value)
    {
        UnityEditor.SerializedProperty p = so.FindProperty(name);
        if (p != null && !Mathf.Approximately(p.floatValue, value)) p.floatValue = value;
    }
#endif

    protected virtual void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.1f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, activationRange);
    }
}
