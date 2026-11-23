using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Kill/return volume for a bottomless pit or a deep-water basin. A trigger BoxCollider covers the hole or
/// basin (its top sits below the walkable surface, so standing on a bank, stone, log or deck never touches it).
///
/// Player: takes <see cref="playerDamage"/> through <c>Health.TakeDamage(info, ignoreIFrames)</c> (knockback 0),
/// input is switched off, the screen fades out, and after the sink delay the player is teleported to the most
/// recently activated <see cref="RespawnAnchor"/> among <see cref="anchors"/> (or the first one), fades back in and
/// regains control. The whole sequence runs on SCALED time and waits while the game is paused
/// (<see cref="PlayerInputHandler.IsPaused"/> is set by both the pause menu and the level-end overlay), so it can
/// never teleport or re-enable input behind a menu. Input is only re-enabled if this zone disabled it and the
/// player is not dead; a death during the fall follows the normal death flow (no teleport).
/// Enemies fall to their death (<c>Health.Kill</c>) and are deactivated after a delay; other bodies are
/// deactivated after a short delay.
/// Extends <see cref="HazardBase"/> only for the shared gizmo and activation fields; it does not cycle.
/// </summary>
public class FallZone : HazardBase
{
    public enum Kind { Pit, Water }

    // Only one fall sequence at a time (two overlapping zones, or the same zone re-entered).
    private static FallZone activeSequence;

    [Header("Zone")]
    [SerializeField] private Kind kind = Kind.Water;
    [Tooltip("Return points. The player goes to the most recently activated one among these (or the first).")]
    [SerializeField] private RespawnAnchor[] anchors;
    [Tooltip("Water only: the water surface (splash is spawned at its height).")]
    [SerializeField] private Transform surface;

    [Header("Player")]
    [Tooltip("Health lost when the player falls in.")]
    [SerializeField, Min(0f)] private float playerDamage = 20f;
    [Tooltip("True = the fall always hurts, even during invincibility frames.")]
    [SerializeField] private bool ignoreIFrames = true;
    [Tooltip("Seconds between falling in and the return (0.45 water, 0.30 pit).")]
    [SerializeField, Min(0.05f)] private float sinkDelay = 0.45f;
    [Tooltip("Seconds of fade to black at the start of the fall.")]
    [SerializeField, Min(0f)] private float fadeOut = 0.25f;
    [Tooltip("Seconds of fade back in after the return.")]
    [SerializeField, Min(0f)] private float fadeIn = 0.3f;
    [Tooltip("Seconds after falling in before player input is enabled again (the I-frames cover the rest).")]
    [SerializeField, Min(0.1f)] private float inputLock = 0.6f;

    [Header("Enemies and objects")]
    [Tooltip("Kill enemies that fall in.")]
    [SerializeField] private bool enemyKill = true;
    [Tooltip("Seconds after an enemy fell in before it is deactivated.")]
    [SerializeField, Min(0f)] private float enemyCleanupDelay = 1.5f;
    [Tooltip("Seconds after any other body (not player, not enemy) fell in before it is deactivated.")]
    [SerializeField, Min(0f)] private float objectCleanupDelay = 0.5f;

    [Header("Feedback (optional)")]
    [Tooltip("Spawned at the surface when something falls into water.")]
    [SerializeField] private GameObject splashPrefab;
    [SerializeField] private AudioClip splashClip;
    [Tooltip("Pit fall sound (a short whoosh).")]
    [SerializeField] private AudioClip whooshClip;
    [Tooltip("Camera shake amplitude when the player falls (0 = none).")]
    [SerializeField, Min(0f)] private float shakeAmplitude = 0.15f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private bool sequenceRunning;

    public Kind ZoneKind => kind;
    public float PlayerDamage => playerDamage;
    public float SinkDelay => sinkDelay;
    public RespawnAnchor[] Anchors => anchors;

    private readonly HashSet<Health> handledEnemies = new HashSet<Health>();
    private PlayerInputHandler input;
    private ScreenFader fader;
    private ThirdPersonCamera cameraRig;

    protected override void Start()
    {
        base.Start();
        input = FindAnyObjectByType<PlayerInputHandler>();
        fader = FindAnyObjectByType<ScreenFader>();
        cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
    }

    private void OnDisable()
    {
        // Scene change or disabled zone: leave no static state behind.
        if (activeSequence == this) activeSequence = null;
        sequenceRunning = false;
    }

    private void OnTriggerEnter(Collider other) => Handle(other);
    private void OnTriggerStay(Collider other) => Handle(other);

    private void Handle(Collider other)
    {
        if (other.isTrigger) return;

        if (other.CompareTag("Player") || other.transform.root.CompareTag("Player"))
        {
            if (activeSequence != null) return; // guard: already falling (this or another zone)
            PlayerController player = other.GetComponentInParent<PlayerController>();
            if (player == null || player.IsDead) return;
            activeSequence = this;
            sequenceRunning = true;
            StartCoroutine(PlayerFall(player));
            return;
        }

        Health health = other.GetComponentInParent<Health>();
        if (health != null)
        {
            if (!enemyKill || health.IsDead && handledEnemies.Contains(health)) return;
            if (handledEnemies.Add(health)) StartCoroutine(EnemyFall(health));
            return;
        }

        Rigidbody body = other.attachedRigidbody;
        if (body != null && handledObjects.Add(body.gameObject)) StartCoroutine(ObjectFall(body.gameObject));
    }

    private readonly HashSet<GameObject> handledObjects = new HashSet<GameObject>();

    // ------------------------------------------------------------------ player

    private IEnumerator PlayerFall(PlayerController player)
    {
        Vector3 at = player.transform.position;
        PlayerHealth health = player.Health;
        bool weDisabledInput = false;

        if (health != null)
        {
            var info = new DamageInfo(playerDamage, gameObject, at, 0f);
            health.TakeDamage(info, ignoreIFrames);
        }

        // A death from the fall disables input through PlayerController's own death gate: nothing more to do then.
        bool deadNow = player.IsDead || (health != null && health.IsDead);
        if (!deadNow && input != null && input.InputEnabled)
        {
            input.SetInputEnabled(false);
            weDisabledInput = true;
        }

        SpawnFeedback(at);
        float t = 0f;
        bool teleported = false;
        bool inputRestored = false;

        while (t < Mathf.Max(inputLock, sinkDelay + fadeIn))
        {
            // Everything below follows scaled time, so a pause (timeScale 0) freezes the whole sequence.
            t += Time.deltaTime;

            if (fader != null)
            {
                if (!teleported) fader.SetAlpha(fadeOut > 0f ? Mathf.Clamp01(t / fadeOut) : 1f);
                else fader.SetAlpha(fadeIn > 0f ? 1f - Mathf.Clamp01((t - sinkDelay) / fadeIn) : 0f);
            }

            if (!teleported && t >= sinkDelay)
            {
                // Died during the sink: normal death flow, no teleport; just clear the fade.
                if (player.IsDead || (health != null && health.IsDead))
                {
                    if (fader != null) fader.SetAlpha(0f);
                    break;
                }
                if (IsPaused()) { t = Mathf.Min(t, sinkDelay); yield return null; continue; }

                RespawnAnchor anchor = PickAnchor();
                if (anchor != null) player.TeleportTo(anchor.SpawnPosition, anchor.Yaw);
                teleported = true;
            }

            if (teleported && !inputRestored && t >= inputLock)
            {
                if (IsPaused()) { yield return null; continue; }
                if (weDisabledInput && !player.IsDead && input != null) input.SetInputEnabled(true);
                inputRestored = true;
            }

            if (teleported && inputRestored && t >= sinkDelay + fadeIn) break;
            yield return null;
        }

        if (fader != null && !(player.IsDead)) fader.SetAlpha(0f);
        // If the loop ended (death) before restoring, never touch input: the death gate owns it.
        sequenceRunning = false;
        if (activeSequence == this) activeSequence = null;
    }

    private bool IsPaused()
    {
        return Time.timeScale <= 0f || (input != null && input.IsPaused);
    }

    private RespawnAnchor PickAnchor()
    {
        if (anchors == null || anchors.Length == 0) return null;
        RespawnAnchor best = null;
        for (int i = 0; i < anchors.Length; i++)
        {
            RespawnAnchor a = anchors[i];
            if (a == null || !a.WasActivated) continue;
            if (best == null || a.ActivatedAt > best.ActivatedAt) best = a;
        }
        if (best != null) return best;
        for (int i = 0; i < anchors.Length; i++) if (anchors[i] != null) return anchors[i];
        return null;
    }

    private void SpawnFeedback(Vector3 at)
    {
        if (kind == Kind.Water)
        {
            float y = surface != null ? surface.position.y : at.y;
            Vector3 p = new Vector3(at.x, y, at.z);
            if (splashPrefab != null)
            {
                GameObject splash = Instantiate(splashPrefab, p, Quaternion.identity);
                ParticleSystem ps = splash.GetComponentInChildren<ParticleSystem>();
                if (ps != null) ps.Play();
                Destroy(splash, 3f);
            }
            PlayAt(splashClip, p, 1f, 1.1f);
        }
        else
        {
            PlayAt(whooshClip, at, 0.7f, 0.55f);
        }
        if (cameraRig != null && shakeAmplitude > 0f) cameraRig.Shake(shakeAmplitude, 0.2f);
    }

    // One-shot at a world point (own temporary source, so pitch changes never touch other sounds).
    private void PlayAt(AudioClip clip, Vector3 point, float volume, float pitch)
    {
        if (clip == null) return;
        var go = new GameObject("FallZoneSfx");
        go.transform.position = point;
        var src = go.AddComponent<AudioSource>();
        src.spatialBlend = 1f;
        src.minDistance = 3f;
        src.maxDistance = 30f;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.pitch = pitch;
        src.clip = clip;
        src.volume = volume;
        src.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.2f);
    }

    // ------------------------------------------------------------------ enemies and objects

    private IEnumerator EnemyFall(Health health)
    {
        Vector3 at = health.transform.position;
        if (kind == Kind.Water)
        {
            float y = surface != null ? surface.position.y : at.y;
            at.y = y;
            if (splashPrefab != null)
            {
                GameObject splash = Instantiate(splashPrefab, at, Quaternion.identity);
                ParticleSystem ps = splash.GetComponentInChildren<ParticleSystem>();
                if (ps != null) ps.Play();
                Destroy(splash, 3f);
            }
            PlayAt(splashClip, at, 0.8f, 1.2f);
        }
        else PlayAt(whooshClip, at, 0.5f, 0.6f);

        health.Kill();
        yield return new WaitForSeconds(enemyCleanupDelay);
        if (health != null) health.gameObject.SetActive(false);
    }

    private IEnumerator ObjectFall(GameObject go)
    {
        yield return new WaitForSeconds(objectCleanupDelay);
        if (go != null) go.SetActive(false);
    }

    protected override void OnDrawGizmosSelected()
    {
        base.OnDrawGizmosSelected();
        if (TryGetComponent(out BoxCollider box))
        {
            Gizmos.color = kind == Kind.Water ? new Color(0.2f, 0.7f, 1f, 0.9f) : new Color(0.7f, 0.2f, 1f, 0.9f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.center, box.size);
        }
    }

    private void OnValidate()
    {
        playerDamage = Mathf.Max(0f, playerDamage);
    }
}
