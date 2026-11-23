using System;
using UnityEngine;

/// <summary>
/// Deterministic rockfall over a narrow bridge. Each slot is a spot on the deck (distance <see cref="Slot.s"/>
/// from the entry bank) that is struck once per <see cref="period"/> at <see cref="Slot.impactTime"/> seconds
/// into the cycle. Before every strike a flat red ring marks the spot and fills for <see cref="warningDuration"/>;
/// then the boulder falls (<see cref="fallDuration"/>), one sphere test at the deck damages the player, the
/// boulder carries on through the deck into the pit and disappears (no rubble, no collider).
///
/// Knock-off: the hit is delivered with an explicit sideways direction (perpendicular to the deck, towards the
/// side the player stands on, +1 when centred) and speed <see cref="knockOffSpeed"/>, through
/// <see cref="IDamageable.TakeDamage"/> with a <see cref="DamageInfo"/> built with the six-argument constructor.
/// Targets are filtered like <see cref="DamageSource"/> does: layer mask, Player tag (on the collider or its root),
/// never this object's own hierarchy. Choose <see cref="knockOffSpeed"/> so the player's knockback distance
/// (strength * speed)^2 / (2 * deceleration) clears half the deck width; the level builder checks this.
///
/// The cycle starts <see cref="firstDelay"/> seconds after the player comes within the activation range and
/// stops when the player leaves it. Transform layout: this object sits at the entry bank edge on the deck
/// centreline with local +Z pointing along the bridge towards the exit bank and local +X across the deck.
/// </summary>
public class BridgeRockfall : HazardBase
{
    [Serializable]
    public struct Slot
    {
        [Tooltip("Distance along the bridge from the entry bank (m).")]
        public float s;
        [Tooltip("Seconds from the start of the cycle to the impact.")]
        public float impactTime;
    }

    private const float ContinueDuration = 0.5f;
    private const float ContinueDepth = 12f;
    private const float MarkerLift = 0.12f;
    private const float DipHeight = 0.05f;
    private const float DipDuration = 0.25f;
    private const float PlayerRadius = 0.35f;

    [Header("Bridge")]
    [Tooltip("Bridge length (m), entry bank to exit bank.")]
    [SerializeField, Min(2f)] private float length = 14f;
    [Tooltip("Deck width (m).")]
    [SerializeField, Min(0.5f)] private float bridgeWidth = 2f;

    [Header("Pattern")]
    [Tooltip("Seconds between the repeats of the whole pattern.")]
    [SerializeField, Min(1f)] private float period = 6f;
    [Tooltip("Strike spots. Impacts of different slots should be at least 1 s apart (one boulder is reused).")]
    [SerializeField] private Slot[] slots = { new Slot { s = 7f, impactTime = 0f } };
    [Tooltip("Seconds after the player comes into range before the cycle starts (at least warning + fall).")]
    [SerializeField, Min(0f)] private float firstDelay = 2f;

    [Header("Timing (seconds)")]
    [Tooltip("Marker time before the rock falls (minimum 1 s).")]
    [SerializeField, Min(1f)] private float warningDuration = 1.5f;
    [SerializeField, Min(0.1f)] private float fallDuration = 0.45f;
    [Tooltip("Height above the deck the boulder falls from (m).")]
    [SerializeField, Min(2f)] private float dropHeight = 20f;

    [Header("Damage")]
    [SerializeField, Min(0f)] private float impactRadius = 1.6f;
    [SerializeField, Min(0f)] private float damage = 10f;
    [Tooltip("Sideways push speed (m/s). The push distance is (strength * speed)^2 / (2 * deceleration) of the player's knockback.")]
    [SerializeField, Min(0f)] private float knockOffSpeed = 10f;
    [Tooltip("Small upward pop (m/s) so the player lifts off the deck.")]
    [SerializeField, Min(0f)] private float knockOffUp = 2f;
    [Tooltip("Kept at or above the player's I-frame time (1 s).")]
    [SerializeField, Min(1f)] private float contactInterval = 1f;
    [Tooltip("Only objects with this tag (on them or their root) take damage.")]
    [SerializeField] private string targetTag = "Player";
    [Tooltip("Only objects on these layers can be damaged.")]
    [SerializeField] private LayerMask targetLayers = ~0;

    [Header("Start lamp")]
    [Tooltip("Show the lamp at the entry bank: green when a walker starting now is safe, amber for the last 0.8 s, red otherwise.")]
    [SerializeField] private bool showLamp = true;
    [Tooltip("Walking speed (m/s) used to judge whether starting now is safe.")]
    [SerializeField, Min(0.5f)] private float designSpeed = 4f;
    [SerializeField] private Renderer startLamp;
    [SerializeField, ColorUsage(false, true)] private Color lampGreen = new Color(0.2f, 2.5f, 0.4f);
    [SerializeField, ColorUsage(false, true)] private Color lampAmber = new Color(3f, 1.6f, 0.1f);
    [SerializeField, ColorUsage(false, true)] private Color lampRed = new Color(3f, 0.15f, 0.1f);

    [Header("References")]
    [Tooltip("One ring marker per slot (parent object; scaled to the impact radius, placed on the deck).")]
    [SerializeField] private Transform[] markers;
    [Tooltip("Inner fill of each marker (grows from 0 to the full size during the warning).")]
    [SerializeField] private Transform[] markerFills;
    [Tooltip("Boulder visual, reused by every slot. Hidden while idle.")]
    [SerializeField] private Transform boulder;
    [Tooltip("Deck visual that dips 5 cm on each impact. Optional.")]
    [SerializeField] private Transform deckVisual;
    [Tooltip("Optional dust prefab spawned at each impact (e.g. Enemy_LandingDust).")]
    [SerializeField] private GameObject dustPrefab;
    [SerializeField] private AudioClip warningClip;
    [SerializeField] private AudioClip impactClip;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private bool running;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    public float Length => length;
    public float BridgeWidth => bridgeWidth;
    public float Period => period;
    public float WarningDuration => warningDuration;
    public float FallDuration => fallDuration;
    public float ImpactRadius => impactRadius;
    public float KnockOffSpeed => knockOffSpeed;
    public float KnockOffUp => knockOffUp;
    public float ContactInterval => contactInterval;
    public float FirstDelay => firstDelay;
    public bool ShowLamp => showLamp;
    public float DesignSpeed => designSpeed;
    public Slot[] Slots => slots;

    private MaterialPropertyBlock lampBlock;
    private float cycleStart;
    private int[] lastImpactCycle;
    private int[] lastWarnCycle;
    private float lastImpactAt = -100f;
    private readonly System.Collections.Generic.List<Transform> hitRoots = new System.Collections.Generic.List<Transform>(4);

    protected override void Awake()
    {
        base.Awake();
        lampBlock = new MaterialPropertyBlock(); // never in a field initializer
        lastImpactCycle = new int[slots != null ? slots.Length : 0];
        lastWarnCycle = new int[lastImpactCycle.Length];
        for (int i = 0; i < lastImpactCycle.Length; i++) lastImpactCycle[i] = lastWarnCycle[i] = int.MinValue;
        HideVisuals();
        if (startLamp != null) startLamp.gameObject.SetActive(showLamp);
    }

    private void OnDisable()
    {
        running = false;
        HideVisuals();
    }

    private void Update()
    {
        TickRange();

        if (!running)
        {
            if (PlayerInRange)
            {
                running = true;
                cycleStart = Time.time + Mathf.Max(firstDelay, warningDuration + fallDuration);
                for (int i = 0; i < lastImpactCycle.Length; i++) lastImpactCycle[i] = lastWarnCycle[i] = int.MinValue;
            }
            UpdateLamp(false);
            return;
        }
        if (!PlayerInRange)
        {
            running = false;
            HideVisuals();
            UpdateLamp(false);
            return;
        }

        float t = Time.time - cycleStart;
        float lead = warningDuration + fallDuration;
        bool boulderUsed = false;

        for (int i = 0; i < slots.Length; i++)
        {
            float u = t - slots[i].impactTime + lead;       // 0 = warning starts, lead = impact
            if (u < 0f) { SetMarker(i, false, 0f); continue; }
            int cycle = Mathf.FloorToInt(u / period);
            float phase = u - cycle * period;

            if (phase < warningDuration)
            {
                SetMarker(i, true, phase / warningDuration);
                if (lastWarnCycle[i] != cycle)
                {
                    lastWarnCycle[i] = cycle;
                    PlaySfx(warningClip, 0.8f, 0.7f); // one charge sound per warning
                }
            }
            else if (phase < lead)
            {
                SetMarker(i, true, 1f);
                float k = Mathf.Clamp01((phase - warningDuration) / fallDuration);
                PlaceBoulder(i, Mathf.Lerp(dropHeight, 0f, k * k), 1f);
                boulderUsed = true;
            }
            else
            {
                SetMarker(i, false, 0f);
                if (lastImpactCycle[i] != cycle)
                {
                    lastImpactCycle[i] = cycle;
                    Impact(i);
                }
                float after = phase - lead;
                if (after < ContinueDuration)
                {
                    float k = after / ContinueDuration;
                    PlaceBoulder(i, -ContinueDepth * k, 1f - k * k);
                    boulderUsed = true;
                }
            }
        }

        if (!boulderUsed && boulder != null && boulder.gameObject.activeSelf) boulder.gameObject.SetActive(false);
        AnimateDeck();
        UpdateLamp(true);
    }

    // ---- per-slot helpers ----

    private Vector3 SlotWorld(int i) => transform.TransformPoint(new Vector3(0f, 0f, slots[i].s));

    private void SetMarker(int i, bool on, float fill)
    {
        if (markers != null && i < markers.Length && markers[i] != null)
        {
            if (markers[i].gameObject.activeSelf != on) markers[i].gameObject.SetActive(on);
            if (on)
            {
                markers[i].position = SlotWorld(i) + Vector3.up * MarkerLift;
                markers[i].localScale = new Vector3(impactRadius, 1f, impactRadius);
            }
        }
        if (on && markerFills != null && i < markerFills.Length && markerFills[i] != null)
        {
            float s = Mathf.Max(0.001f, fill);
            markerFills[i].localScale = new Vector3(s, 1f, s);
        }
    }

    private void PlaceBoulder(int slot, float heightAboveDeck, float scale)
    {
        if (boulder == null) return;
        if (!boulder.gameObject.activeSelf) boulder.gameObject.SetActive(true);
        boulder.position = SlotWorld(slot) + Vector3.up * heightAboveDeck;
        boulder.localScale = Vector3.one * Mathf.Max(0.01f, scale) * BoulderBaseScale;
    }

    private float boulderBaseScale = -1f;
    private float BoulderBaseScale
    {
        get
        {
            if (boulderBaseScale < 0f) boulderBaseScale = boulder != null ? boulder.localScale.x : 1f;
            return boulderBaseScale;
        }
    }

    private void Impact(int slot)
    {
        Vector3 centre = SlotWorld(slot);
        lastImpactAt = Time.time;
        Vector3 across = transform.right;
        Collider[] found = Physics.OverlapSphere(centre + Vector3.up * 0.5f, impactRadius, targetLayers, QueryTriggerInteraction.Ignore);
        hitRoots.Clear();
        for (int i = 0; i < found.Length; i++)
        {
            Collider col = found[i];
            Transform root = col.transform.root;
            if (hitRoots.Contains(root)) continue; // one hit per target, not per collider
            IDamageable target = FindTarget(col);
            if (target == null || target.IsDead) continue;

            // Sideways, perpendicular to the deck, towards the side the player stands on (+1 when centred).
            float lateral = Vector3.Dot(col.transform.root.position - centre, across);
            float side = lateral < -0.01f ? -1f : 1f;
            Vector3 point = col.ClosestPoint(centre);
            var info = new DamageInfo(damage, gameObject, point, knockOffSpeed, across * side, knockOffUp);
            if (target.TakeDamage(info)) hitRoots.Add(root);
        }

        if (dustPrefab != null)
        {
            GameObject dust = Instantiate(dustPrefab, centre, Quaternion.identity);
            ParticleSystem ps = dust.GetComponentInChildren<ParticleSystem>();
            if (ps != null) ps.Play();
            Destroy(dust, 3f);
        }
        PlaySfx(impactClip, 1f, 0.9f);
    }

    // Same filtering rules as DamageSource.FindTarget (layer, tag on the object or its root, never ourselves).
    private IDamageable FindTarget(Collider other)
    {
        if ((targetLayers.value & (1 << other.gameObject.layer)) == 0) return null;
        if (other.transform.root == transform.root) return null;
        if (!string.IsNullOrEmpty(targetTag) && !other.CompareTag(targetTag) && !other.transform.root.CompareTag(targetTag))
            return null;
        return other.GetComponentInParent<IDamageable>();
    }

    // ---- deck dip ----

    private Vector3 deckRest;
    private bool deckRestKnown;

    private void AnimateDeck()
    {
        if (deckVisual == null) return;
        if (!deckRestKnown) { deckRest = deckVisual.localPosition; deckRestKnown = true; }
        float since = Time.time - lastImpactAt;
        float dip = since >= 0f && since < DipDuration ? DipHeight * Mathf.Sin(since / DipDuration * Mathf.PI) : 0f;
        Vector3 p = deckRest;
        p.y -= dip;
        deckVisual.localPosition = p;
    }

    // ---- start lamp ----

    /// <summary>
    /// True when a walker (at <see cref="designSpeed"/>) who enters the deck at <paramref name="startTime"/>
    /// (seconds into the cycle) is never inside an impact radius at an impact. Used by the lamp.
    /// </summary>
    public bool IsSafeStart(float startTime)
    {
        float halfWindow = (impactRadius + PlayerRadius) / designSpeed;
        for (int i = 0; i < slots.Length; i++)
        {
            float pass = startTime + slots[i].s / designSpeed;
            float rel = pass - slots[i].impactTime;
            float nearest = Mathf.Abs(Mathf.Repeat(rel + period * 0.5f, period) - period * 0.5f);
            if (nearest < halfWindow) return false;
        }
        return true;
    }

    private void UpdateLamp(bool active)
    {
        if (startLamp == null || !showLamp || lampBlock == null) return;
        Color c = lampRed;
        if (active)
        {
            float t = Time.time - cycleStart;
            if (IsSafeStart(t)) c = IsSafeStart(t + 0.8f) ? lampGreen : lampAmber;
        }
        lampBlock.Clear();
        lampBlock.SetColor(EmissionColorId, c);
        startLamp.SetPropertyBlock(lampBlock);
    }

    private void HideVisuals()
    {
        if (markers != null)
            foreach (Transform m in markers) if (m != null) m.gameObject.SetActive(false);
        if (boulder != null) boulder.gameObject.SetActive(false);
    }

    private void OnValidate()
    {
        warningDuration = Mathf.Max(1f, warningDuration);
        contactInterval = Mathf.Max(1f, contactInterval);
        firstDelay = Mathf.Max(firstDelay, warningDuration + fallDuration);
        if (slots != null)
            for (int i = 0; i < slots.Length; i++)
                slots[i].s = Mathf.Clamp(slots[i].s, 0f, length);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.6f, 0.4f, 0.2f, 0.9f);
        Gizmos.DrawWireCube(new Vector3(0f, 0f, length * 0.5f), new Vector3(bridgeWidth, 0.1f, length));
        Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.9f);
        if (slots != null)
            foreach (Slot s in slots) Gizmos.DrawWireSphere(new Vector3(0f, 0.5f, s.s), impactRadius);
    }
}
