using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>One attack in the combo: its clip, timing (normalized 0..1 of the clip), damage and hit volume.</summary>
[Serializable]
public class ComboAttack
{
    public string name = "Attack";
    [Tooltip("Clip played by the matching Animator state (Attack1/2/3). Used for its length.")]
    public AnimationClip clip;
    [Tooltip("Playback speed. Written to the Animator's AttackSpeed parameter, so script and animation stay in sync.")]
    [Range(0.25f, 3f)] public float playbackSpeed = 1f;
    [Tooltip("Normalized clip time the attack starts from. Skips the clip's wind-up so the strike comes " +
             "out sooner after the button press. Synced in the Editor to the Offset of the Animator's " +
             "Any State → AttackN transition, so hit/chain times below stay in the clip's own timeline.")]
    [Range(0f, 0.9f)] public float startOffset = 0f;

    [Header("Hit")]
    [Min(0f)] public float damage = 10f;
    [Tooltip("Normalized clip time when the hit volume becomes active.")]
    [Range(0f, 1f)] public float hitStart = 0.4f;
    [Tooltip("Normalized clip time when the hit volume turns off.")]
    [Range(0f, 1f)] public float hitEnd = 0.6f;
    [Tooltip("Hit sphere centre in the player's local space (z = forward).")]
    public Vector3 hitCenter = new Vector3(0f, 0.8f, 0.9f);
    [Min(0.05f)] public float hitRadius = 0.9f;

    [Header("Flow")]
    [Tooltip("Normalized clip time at which this attack is 'finished': a buffered next attack starts here, " +
             "otherwise the combo ends here (the rest of the clip blends back to locomotion).")]
    [Range(0.05f, 1f)] public float chainPoint = 0.75f;
    [Tooltip("Early chain: when a next attack is buffered, it may start (cancelling this attack's recovery) from this " +
             "normalized time instead of waiting for Chain Point. Never earlier than Hit End, so this attack's hit " +
             "always gets its full window. 0 = off (chain at Chain Point). Recovery without a follow-up is unchanged.")]
    [Range(0f, 1f)] public float chainCancelPoint = 0f;

    /// <summary>Normalized time at which a buffered next attack starts.</summary>
    public float EffectiveChainPoint => chainCancelPoint > 0f ? Mathf.Clamp(chainCancelPoint, hitEnd, chainPoint) : chainPoint;

    [Header("Knockback (0 = none)")]
    [Tooltip("Horizontal knockback speed (m/s) along the player's facing.")]
    [Min(0f)] public float knockbackHorizontal = 0f;
    [Tooltip("Upward knockback speed (m/s).")]
    [Min(0f)] public float knockbackVertical = 0f;

    public float Duration => clip != null ? clip.length / Mathf.Max(0.01f, playbackSpeed) : 1f;
}

/// <summary>
/// Sequential melee combo (Punch → Uppercut → Kick by default). Owns combo flow, the three
/// independent timers, and hit detection; it never moves the player. <see cref="PlayerController"/>
/// ticks it with the device-agnostic attack press and applies <see cref="MoveSpeedMultiplier"/>,
/// <see cref="AllowRotation"/> and <see cref="BlocksJump"/> to the existing movement.
///
/// <see cref="ComboAttack.startOffset"/> is copied to the Offset of the matching Any State transition
/// whenever it is edited (Editor only), because a state's Cycle Offset is ignored by non-looping clips.
///
/// Timers:
///  • Restart cooldown — after a combo ends (finished or dropped), wait this long before a new one.
///  • Combo continuation window — a press up to this many seconds before the current attack's chain
///    point is buffered and fires exactly at the chain point (or immediately during the late grace).
///    Earlier presses are ignored, so the next attack can never start early or skip one.
///  • Spam prevention — presses closer than this to the last accepted press are ignored.
///
/// Animator contract (PlayerAnimator.controller): Trigger "Attack", Int "ComboStep" (1..N, 0 = none),
/// Float "AttackSpeed"; Any State → AttackN on (Attack, ComboStep == N); AttackN → Locomotion on ComboStep == 0.
/// </summary>
public class PlayerMeleeCombo : MonoBehaviour
{
    public enum Phase { Ready, Attacking, Cooldown }

    [SerializeField] private Animator animator;
    [SerializeField] private ComboAttack[] attacks = Array.Empty<ComboAttack>();

    [Header("Timers")]
    [Tooltip("Seconds after a combo ends before a new combo can start.")]
    [SerializeField, Range(0f, 3f)] private float restartCooldown = 0.35f;
    [Tooltip("Seconds before the current attack's chain point during which an attack press is buffered. " +
             "Presses earlier than this are ignored.")]
    [SerializeField, Range(0.05f, 1.5f)] private float comboInputWindow = 0.45f;
    [Tooltip("Seconds after the chain point during which a (late) press still continues the combo.")]
    [SerializeField, Range(0f, 0.6f)] private float comboLateGrace = 0.15f;
    [Tooltip("Minimum seconds between accepted attack presses (anti-mash). Ignored presses don't reset it.")]
    [SerializeField, Range(0f, 1f)] private float inputSpamCooldown = 0.15f;

    [Header("Movement while attacking")]
    [Tooltip("Move-input scale while an attack is playing (0 = rooted, 1 = full speed).")]
    [SerializeField, Range(0f, 1f)] private float moveSpeedMultiplier = 0.25f;
    [Tooltip("Keep facing fixed during an attack so the hit goes where it was aimed.")]
    [SerializeField] private bool lockRotationWhileAttacking = true;
    [Tooltip("Only start a combo on the ground; leaving the ground cancels it.")]
    [SerializeField] private bool requireGrounded = true;

    [Header("Hit Detection")]
    [SerializeField] private LayerMask hitLayers = ~0;
    [SerializeField] private bool drawGizmos = true;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private Phase phase = Phase.Ready;
    [SerializeField, ReadOnly] private int currentAttack = -1;
    [SerializeField, ReadOnly] private bool inputBuffered;

    public Phase CurrentPhase => phase;
    public int CurrentAttackIndex => currentAttack;
    public int AttackCount => attacks.Length;
    public bool IsAttacking => phase == Phase.Attacking;
    public bool InputBuffered => inputBuffered;
    /// <summary>Normalized time (0..1) of the current attack clip; -1 when not attacking.</summary>
    public float AttackNormalizedTime => IsAttacking ? attackTime / attacks[currentAttack].Duration : -1f;
    public float MoveSpeedMultiplier => IsAttacking ? moveSpeedMultiplier : 1f;
    public bool AllowRotation => !(IsAttacking && lockRotationWhileAttacking);
    public bool BlocksJump => IsAttacking;

    /// <summary>Settings of attack <paramref name="index"/> (read-only use).</summary>
    public ComboAttack GetAttack(int index) => attacks[index];
    /// <summary>True while the current attack's hit volume is live, i.e. while it can deal damage.</summary>
    public bool IsHitWindowActive => IsAttacking && InHitWindow(attacks[currentAttack], AttackNormalizedTime);
    /// <summary>World-space centre of attack <paramref name="index"/>'s hit sphere. The same value hit detection uses.</summary>
    public Vector3 GetHitCenterWorld(int index) => transform.TransformPoint(attacks[index].hitCenter);
    /// <summary>World-space radius of attack <paramref name="index"/>'s hit sphere. The same value hit detection uses.</summary>
    public float GetHitRadiusWorld(int index) => attacks[index].hitRadius;

    private static bool InHitWindow(ComboAttack a, float normalizedTime) =>
        normalizedTime >= a.hitStart && normalizedTime <= a.hitEnd;

    /// <summary>(attackIndex) — an attack started playing.</summary>
    public event Action<int> AttackStarted;
    /// <summary>(attackIndex, target, info) — a hit was accepted by a target.</summary>
    public event Action<int, IDamageable, DamageInfo> HitLanded;
    /// <summary>(completed) — the combo ended; true if the final attack finished.</summary>
    public event Action<bool> ComboEnded;

    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int ComboStepHash = Animator.StringToHash("ComboStep");
    private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");

    private readonly HashSet<IDamageable> hitThisSwing = new HashSet<IDamageable>();
    private readonly Collider[] overlap = new Collider[16];
    private float attackTime;
    private bool chainReached;
    private float timeSinceChain;
    private float lastAcceptedPress = float.NegativeInfinity;
    private float cooldownUntil;

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void OnDisable()
    {
        if (IsAttacking) EndCombo(false);
    }

    /// <summary>Advances the combo. Call once per frame from the player controller.</summary>
    /// <param name="attackPressed">Attack input went down this frame.</param>
    /// <param name="canAttack">Player is alive and in control (not stunned/dead).</param>
    /// <param name="grounded">Player is on the ground.</param>
    public void Tick(bool attackPressed, bool canAttack, bool grounded, float deltaTime)
    {
        if (attacks.Length == 0) return;
        bool allowed = canAttack && (grounded || !requireGrounded);

        if (IsAttacking && !allowed) EndCombo(false); // knocked back, died or left the ground
        if (phase == Phase.Cooldown && Time.time >= cooldownUntil) phase = Phase.Ready;

        if (attackPressed && allowed) HandlePress();
        if (IsAttacking) TickAttack(deltaTime);
    }

    /// <summary>Drops any attack in progress (respawn).</summary>
    public void CancelCombo()
    {
        if (IsAttacking) EndCombo(false);
    }

    private void HandlePress()
    {
        float now = Time.time;
        if (now - lastAcceptedPress < inputSpamCooldown) return; // mashing

        switch (phase)
        {
            case Phase.Ready:
                Accept(now);
                StartAttack(0);
                break;

            case Phase.Attacking:
                if (inputBuffered || currentAttack >= attacks.Length - 1) return; // already queued / final hit
                if (chainReached)
                {
                    // Late press inside the grace period: continue straight away.
                    Accept(now);
                    StartAttack(currentAttack + 1);
                    return;
                }
                ComboAttack a = attacks[currentAttack];
                // The input window is measured to the point where the next attack would actually start.
                float secondsToChain = a.EffectiveChainPoint * a.Duration - attackTime;
                if (secondsToChain <= comboInputWindow)
                {
                    Accept(now);
                    inputBuffered = true; // fires at the chain point, never earlier
                }
                break; // too early: ignored

            case Phase.Cooldown:
                break; // restart cooldown still running
        }
    }

    private void Accept(float now) => lastAcceptedPress = now;

    private void TickAttack(float deltaTime)
    {
        ComboAttack a = attacks[currentAttack];
        attackTime += deltaTime;
        float n = attackTime / a.Duration;

        if (InHitWindow(a, n)) DetectHits(a);

        // Early chain: a buffered follow-up starts as soon as the effective chain point (>= hit end) is reached.
        if (!chainReached && inputBuffered && currentAttack < attacks.Length - 1 && n >= a.EffectiveChainPoint)
        {
            StartAttack(currentAttack + 1);
            return;
        }

        if (!chainReached && n >= a.chainPoint)
        {
            chainReached = true;
            timeSinceChain = 0f;
            bool hasNext = currentAttack < attacks.Length - 1;
            if (inputBuffered && hasNext) { StartAttack(currentAttack + 1); return; }
            if (!hasNext) { EndCombo(true); return; }
        }

        if (chainReached)
        {
            timeSinceChain += deltaTime;
            if (timeSinceChain > comboLateGrace) EndCombo(false); // nobody pressed: combo dropped
        }
    }

    private void StartAttack(int index)
    {
        ComboAttack a = attacks[index];
        phase = Phase.Attacking;
        currentAttack = index;
        attackTime = a.startOffset * a.Duration; // skip the wind-up; timing stays in clip-normalized terms
        chainReached = false;
        inputBuffered = false;
        hitThisSwing.Clear();

        if (animator != null)
        {
            animator.SetFloat(AttackSpeedHash, a.playbackSpeed);
            animator.SetInteger(ComboStepHash, index + 1);
            animator.SetTrigger(AttackHash);
        }
        AttackStarted?.Invoke(index);
    }

    private void EndCombo(bool completed)
    {
        phase = restartCooldown > 0f ? Phase.Cooldown : Phase.Ready;
        cooldownUntil = Time.time + restartCooldown;
        currentAttack = -1;
        inputBuffered = false;
        chainReached = false;
        hitThisSwing.Clear();

        if (animator != null)
        {
            animator.ResetTrigger(AttackHash);
            animator.SetInteger(ComboStepHash, 0);
        }
        ComboEnded?.Invoke(completed);
    }

    private void DetectHits(ComboAttack a)
    {
        Vector3 center = GetHitCenterWorld(currentAttack);
        int count = Physics.OverlapSphereNonAlloc(center, GetHitRadiusWorld(currentAttack), overlap, hitLayers, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = overlap[i];
            if (col.transform.root == transform.root) continue; // never hit ourselves
            // Solid colliders and Hurtbox triggers can be hit; other triggers (e.g. an enemy's damage zone) can't.
            if (col.isTrigger && !col.TryGetComponent(out Hurtbox _)) continue;
            IDamageable target = col.GetComponentInParent<IDamageable>();
            if (target == null || target.IsDead || hitThisSwing.Contains(target)) continue;

            Vector3 point = col.ClosestPoint(center);
            DamageInfo info = a.knockbackHorizontal > 0f || a.knockbackVertical > 0f
                ? new DamageInfo(a.damage, gameObject, point, a.knockbackHorizontal, transform.forward, a.knockbackVertical)
                : new DamageInfo(a.damage, gameObject, point);

            // One landed hit per target per swing. A hit refused by I-frames may still land later in
            // the same active window, but never more than once.
            if (target.TakeDamage(info))
            {
                hitThisSwing.Add(target);
                HitLanded?.Invoke(currentAttack, target, info);
            }
        }
    }

    private void OnValidate()
    {
        if (attacks == null) return;
        foreach (var a in attacks)
        {
            if (a == null) continue;
            if (a.hitEnd < a.hitStart) a.hitEnd = a.hitStart;
            if (a.startOffset > a.hitStart) a.startOffset = a.hitStart; // never skip past the hit
            if (a.chainCancelPoint > 0f) a.chainCancelPoint = Mathf.Clamp(a.chainCancelPoint, a.hitEnd, a.chainPoint);
        }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += SyncTransitionOffsets; // assets can't be edited inside OnValidate
#endif
    }

#if UNITY_EDITOR
    /// <summary>Writes each attack's <see cref="ComboAttack.startOffset"/> into the Animator controller.</summary>
    private void SyncTransitionOffsets()
    {
        if (this == null || Application.isPlaying) return;
        Animator anim = animator != null ? animator : GetComponentInChildren<Animator>();
        if (anim == null || !(anim.runtimeAnimatorController is UnityEditor.Animations.AnimatorController controller)) return;

        foreach (var layer in controller.layers)
        foreach (var transition in layer.stateMachine.anyStateTransitions)
        foreach (var condition in transition.conditions)
        {
            if (condition.parameter != "ComboStep" || condition.mode != UnityEditor.Animations.AnimatorConditionMode.Equals)
                continue;
            int index = Mathf.RoundToInt(condition.threshold) - 1;
            if (index < 0 || index >= attacks.Length || attacks[index] == null) continue;
            if (Mathf.Approximately(transition.offset, attacks[index].startOffset)) continue;

            UnityEditor.Undo.RecordObject(transition, "Sync attack start offset");
            transition.offset = attacks[index].startOffset;
            UnityEditor.EditorUtility.SetDirty(transition);
            UnityEditor.EditorUtility.SetDirty(controller);
        }
    }
#endif

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos || attacks == null) return;
        for (int i = 0; i < attacks.Length; i++)
        {
            var a = attacks[i];
            if (a == null) continue;
            bool active = IsAttacking && i == currentAttack;
            Gizmos.color = active ? new Color(1f, 0.2f, 0.2f, 0.9f) : new Color(1f, 0.6f, 0.1f, 0.35f);
            Gizmos.DrawWireSphere(transform.TransformPoint(a.hitCenter), a.hitRadius);
        }
    }
}
