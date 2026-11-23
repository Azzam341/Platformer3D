using UnityEngine;

/// <summary>
/// Explicit safe return point for <see cref="FallZone"/>s. Sits on solid, flat ground clear of edges. When the
/// player walks into its trigger box it records the time; a FallZone returns the player to the most recently
/// activated anchor among its own list. Provides <see cref="SpawnPosition"/> and <see cref="Yaw"/> (route direction).
/// The trigger needs a (kinematic) Rigidbody or the player's CharacterController to raise events.
/// </summary>
public class RespawnAnchor : MonoBehaviour
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Tooltip("Where the player appears (a child on the ground). Empty = this object.")]
    [SerializeField] private Transform spawnPoint;
    [Tooltip("Facing of the player after a return (degrees, 0 = +Z). Set to the route direction.")]
    [SerializeField] private float yaw;
    [Tooltip("Tag of the player.")]
    [SerializeField] private string playerTag = "Player";

    [Header("Feedback (optional)")]
    [Tooltip("Ring that brightens once when the anchor is activated.")]
    [SerializeField] private Renderer ring;
    [SerializeField, ColorUsage(false, true)] private Color idleGlow = new Color(0.1f, 0.4f, 0.45f);
    [SerializeField, ColorUsage(false, true)] private Color activeGlow = new Color(0.8f, 3.1f, 4.0f);
    [Tooltip("Seconds the ring takes to fade from the bright flash back to the idle glow.")]
    [SerializeField, Min(0.1f)] private float flashFade = 1.5f;
    [SerializeField] private AudioClip chimeClip;
    [SerializeField, Range(0f, 1f)] private float chimeVolume = 0.25f;

    /// <summary>World position the player is placed at.</summary>
    public Vector3 SpawnPosition => spawnPoint != null ? spawnPoint.position : transform.position;
    /// <summary>Facing in degrees.</summary>
    public float Yaw => yaw;
    /// <summary>Time.time of the latest activation, or -1 if never activated.</summary>
    public float ActivatedAt { get; private set; } = -1f;
    /// <summary>True once the player has touched this anchor.</summary>
    public bool WasActivated => ActivatedAt >= 0f;

    private MaterialPropertyBlock block;
    private AudioSource audioSource;
    private float flashTimeLeft;

    private void Awake()
    {
        block = new MaterialPropertyBlock(); // never in a field initializer
        ApplyGlow(0f);
    }

    private void OnTriggerEnter(Collider other) => TryActivate(other);

    private void OnTriggerStay(Collider other)
    {
        // Standing inside keeps the anchor "most recent" without spamming the chime.
        if (IsPlayer(other)) ActivatedAt = Time.time;
    }

    private bool IsPlayer(Collider other) => other.CompareTag(playerTag) || other.transform.root.CompareTag(playerTag);

    private void TryActivate(Collider other)
    {
        if (!IsPlayer(other)) return;
        bool first = !WasActivated || Time.time - ActivatedAt > 1f;
        ActivatedAt = Time.time;
        if (!first) return;
        flashTimeLeft = flashFade;
        if (chimeClip != null)
        {
            if (audioSource == null) audioSource = GetOrAddSource();
            audioSource.pitch = 1.7f;
            audioSource.PlayOneShot(chimeClip, chimeVolume);
        }
    }

    private AudioSource GetOrAddSource()
    {
        if (!TryGetComponent(out AudioSource src))
        {
            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 1f;
            src.minDistance = 3f;
            src.maxDistance = 25f;
            src.rolloffMode = AudioRolloffMode.Linear;
        }
        return src;
    }

    private void Update()
    {
        if (flashTimeLeft <= 0f) return;
        flashTimeLeft = Mathf.Max(0f, flashTimeLeft - Time.deltaTime);
        ApplyGlow(flashTimeLeft / flashFade);
    }

    private void ApplyGlow(float flash)
    {
        if (ring == null || block == null) return;
        block.Clear();
        block.SetColor(EmissionColorId, Color.Lerp(idleGlow, activeGlow, flash));
        ring.SetPropertyBlock(block);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.5f, 0.9f, 1f, 0.8f);
        Vector3 p = SpawnPosition;
        Gizmos.DrawWireSphere(p + Vector3.up * 0.3f, 0.3f);
        Quaternion r = Quaternion.Euler(0f, yaw, 0f);
        Gizmos.DrawLine(p + Vector3.up * 0.3f, p + Vector3.up * 0.3f + r * Vector3.forward * 1.5f);
        if (TryGetComponent(out BoxCollider box))
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }
}
