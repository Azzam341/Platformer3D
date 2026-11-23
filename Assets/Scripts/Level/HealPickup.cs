using UnityEngine;

/// <summary>
/// One-use heal. When the player walks into the trigger and is not at full health it calls
/// <see cref="Health.Heal"/> and disappears. A player at full health leaves it untouched for later.
/// The gem spins and bobs for readability. Delete the object to remove the pickup.
/// </summary>
public class HealPickup : MonoBehaviour
{
    [Tooltip("Health restored.")]
    [SerializeField, Min(1f)] private float healAmount = 25f;
    [Tooltip("Tag of the player.")]
    [SerializeField] private string playerTag = "Player";
    [Tooltip("Visual to spin and bob. Empty = this object's first child.")]
    [SerializeField] private Transform visual;
    [SerializeField, Min(0f)] private float spinDegreesPerSecond = 90f;
    [SerializeField, Min(0f)] private float bobHeight = 0.12f;
    [SerializeField, Min(0.1f)] private float bobSpeed = 2f;
    [SerializeField] private AudioClip pickupClip;
    [SerializeField, Range(0f, 1f)] private float pickupVolume = 0.6f;

    /// <summary>True after the pickup has been used.</summary>
    public bool Used { get; private set; }

    private Vector3 visualStart;

    private void Awake()
    {
        if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
        if (visual != null) visualStart = visual.localPosition;
    }

    private void Update()
    {
        if (Used || visual == null) return;
        visual.Rotate(0f, spinDegreesPerSecond * Time.deltaTime, 0f, Space.Self);
        Vector3 p = visualStart;
        p.y += Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        visual.localPosition = p;
    }

    private void OnTriggerEnter(Collider other) => TryUse(other);
    private void OnTriggerStay(Collider other) => TryUse(other);

    private void TryUse(Collider other)
    {
        if (Used) return;
        if (!other.CompareTag(playerTag) && !other.transform.root.CompareTag(playerTag)) return;
        Health health = other.GetComponentInParent<Health>();
        if (health == null || health.IsDead || health.CurrentHealth >= health.MaxHealth) return;
        if (health.Heal(healAmount) <= 0f) return;

        Used = true;
        if (pickupClip != null) AudioSource.PlayClipAtPoint(pickupClip, transform.position, pickupVolume);
        gameObject.SetActive(false);
    }
}
