using System;
using UnityEngine;

/// <summary>
/// Punch / Gun combat mode. The switch input (right mouse button, gamepad Y, the touch MODE button) toggles the mode
/// once per press with a short cooldown; a switch requested during a melee swing waits until the swing ends, so the
/// three-hit combo is never cut into an invalid animation state.
///
/// In Gun mode:
///   • the Animator's full-body pistol locomotion layer (idle / walk / run / backwards / strafe / jump, a 2D blend
///     driven by GunX / GunZ, the movement relative to the facing) is faded in; while hovering it hands over to the
///     upper-body pistol layer, so the legs keep the hover pose;
///   • the camera moves to its aim view (over the shoulder, a little higher);
///   • the blaster model is drawn (shown with a short scale-in);
///   • the attack input fires the blaster (<see cref="PlayerGun"/>) instead of punching (<see cref="PlayerMeleeCombo"/>).
/// </summary>
[RequireComponent(typeof(PlayerController))]
public class PlayerWeaponMode : MonoBehaviour
{
    public enum CombatMode { Punch, Gun }

    [SerializeField] private CombatMode startMode = CombatMode.Punch;
    [Tooltip("On: Gun mode is only available once the gun has been found in the story (GameProgress.GunUnlocked, set by " +
             "the Chapter 01 intro). Until then the robot stays in Punch mode and the switch input is ignored. " +
             "Off: the gun is always available (Demo).")]
    [SerializeField] private bool requiresGunUnlock = false;
    [Tooltip("Seconds after a switch during which further switch presses are ignored.")]
    [SerializeField, Range(0f, 1f)] private float switchCooldown = 0.25f;

    [Header("Animation")]
    [Tooltip("Full-body pistol locomotion layer (weight 1 in Gun mode except while hovering).")]
    [SerializeField] private string fullBodyLayerName = "GunLocomotion";
    [Tooltip("Upper-body pistol layer (used in Gun mode while hovering, over the hover legs).")]
    [SerializeField] private string upperBodyLayerName = "GunUpperBody";
    [Tooltip("Seconds to fade the gun layers in or out.")]
    [SerializeField, Range(0.01f, 1f)] private float layerBlendTime = 0.18f;
    [Tooltip("Damping of the GunX / GunZ movement parameters (s).")]
    [SerializeField, Range(0f, 0.5f)] private float moveDamp = 0.1f;

    [Header("Camera")]
    [Tooltip("Found automatically if empty. Its aim view follows the gun blend.")]
    [SerializeField] private ThirdPersonCamera cameraRig;

    [Header("Gun model (shown in Gun mode)")]
    [SerializeField] private GameObject gunModel;
    [Tooltip("Seconds of the draw: the model scales in from half size.")]
    [SerializeField, Range(0f, 0.5f)] private float drawTime = 0.14f;

    [Header("Sound (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip toGunClip;
    [SerializeField] private AudioClip toPunchClip;
    [SerializeField, Range(0f, 1f)] private float volume = 0.6f;

    private static readonly int GunXHash = Animator.StringToHash("GunX");
    private static readonly int GunZHash = Animator.StringToHash("GunZ");

    private PlayerController player;
    private Animator animator;
    private int fullLayer = -1, upperLayer = -1;
    private bool hasMoveParams;
    private float gunWeight;   // overall: how far the gun is out
    private float hoverMix;    // 0 = full-body layer, 1 = upper-body layer
    private float cooldownUntil;
    private bool pendingSwitch;
    private float drawTimer;
    private Vector3 gunModelScale = Vector3.one;

    public CombatMode Mode { get; private set; }
    public bool IsGunMode => Mode == CombatMode.Gun;
    /// <summary>False while this scene requires the gun unlock and the player has not found the gun yet.</summary>
    public bool GunAvailable => !requiresGunUnlock || GameProgress.GunUnlocked;
    /// <summary>How far the gun is out (0..1): the gun animation layers' blend.</summary>
    public float GunWeight => gunWeight;

    /// <summary>Raised after the mode changed.</summary>
    public event Action<CombatMode> ModeChanged;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        animator = GetComponentInChildren<Animator>();
        if (cameraRig == null) cameraRig = FindAnyObjectByType<ThirdPersonCamera>();
        if (animator != null)
        {
            fullLayer = animator.GetLayerIndex(fullBodyLayerName);
            upperLayer = animator.GetLayerIndex(upperBodyLayerName);
            bool x = false, z = false;
            foreach (var p in animator.parameters) { if (p.nameHash == GunXHash) x = true; if (p.nameHash == GunZHash) z = true; }
            hasMoveParams = x && z;
        }
        if (gunModel != null) gunModelScale = gunModel.transform.localScale;
        Mode = startMode == CombatMode.Gun && !GunAvailable ? CombatMode.Punch : startMode;
        gunWeight = IsGunMode ? 1f : 0f;
        Apply();
    }

    private void Start() => ModeChanged?.Invoke(Mode); // let the HUD show the starting mode

    private void Update()
    {
        float dt = Time.deltaTime;
        var input = player.Input;
        // Without the gun there is nothing to switch to.
        if (input != null && input.SwitchModePressed && !player.IsDead && Time.time >= cooldownUntil && (IsGunMode || GunAvailable))
            pendingSwitch = true;

        // A switch waits for a running melee swing to finish (never cuts the combo mid-attack).
        if (pendingSwitch && (player.Combo == null || !player.Combo.IsAttacking))
        {
            pendingSwitch = false;
            SetMode(IsGunMode ? CombatMode.Punch : CombatMode.Gun);
        }

        // Layer blend: gun out or not, and full-body vs upper-body (hovering keeps the hover legs).
        bool gunOut = IsGunMode && !player.IsDead;
        gunWeight = Mathf.MoveTowards(gunWeight, gunOut ? 1f : 0f, dt / layerBlendTime);
        bool hovering = player.StateMachine != null && player.StateMachine.CurrentState == PlayerState.Hovering;
        hoverMix = Mathf.MoveTowards(hoverMix, hovering ? 1f : 0f, dt / layerBlendTime);
        if (animator != null)
        {
            if (fullLayer >= 0) animator.SetLayerWeight(fullLayer, gunWeight * (1f - hoverMix));
            if (upperLayer >= 0) animator.SetLayerWeight(upperLayer, gunWeight * hoverMix);
            if (hasMoveParams) UpdateMoveParams(dt);
        }
        if (cameraRig != null) cameraRig.SetAimBlend(Mathf.SmoothStep(0f, 1f, gunWeight));
        UpdateDraw(dt);
    }

    /// <summary>GunX / GunZ: movement relative to the facing, 0.5 at walking speed and 1 at sprint speed.</summary>
    private void UpdateMoveParams(float dt)
    {
        Vector3 local = Quaternion.Inverse(transform.rotation) * player.Movement.Velocity;
        local.y = 0f;
        float speed = local.magnitude;
        float walk = Mathf.Max(0.01f, player.Movement.WalkSpeed);
        float sprint = Mathf.Max(walk + 0.01f, player.Movement.SprintSpeed);
        float n = speed <= walk ? 0.5f * speed / walk : 0.5f + 0.5f * Mathf.Clamp01((speed - walk) / (sprint - walk));
        Vector3 v = speed > 0.01f ? local / speed * n : Vector3.zero;
        animator.SetFloat(GunXHash, v.x, moveDamp, dt);
        animator.SetFloat(GunZHash, v.z, moveDamp, dt);
    }

    private void UpdateDraw(float dt)
    {
        if (gunModel == null || !gunModel.activeSelf || drawTimer <= 0f) return;
        drawTimer = Mathf.Max(0f, drawTimer - dt);
        float k = drawTime > 0f ? 1f - drawTimer / drawTime : 1f;
        gunModel.transform.localScale = gunModelScale * Mathf.Lerp(0.5f, 1f, 1f - (1f - k) * (1f - k));
    }

    /// <summary>Switches to <paramref name="mode"/> (also usable from UI or scripts).</summary>
    public void SetMode(CombatMode mode) => SetMode(mode, true);

    /// <summary>
    /// Switches to <paramref name="mode"/>. <paramref name="playSound"/> = false switches silently (a story sequence
    /// arming the robot behind a full-screen comic). Gun mode is refused while <see cref="GunAvailable"/> is false.
    /// </summary>
    public void SetMode(CombatMode mode, bool playSound)
    {
        if (mode == Mode) return;
        if (mode == CombatMode.Gun && !GunAvailable) return;
        Mode = mode;
        cooldownUntil = Time.time + switchCooldown;
        Apply();
        if (playSound && audioSource != null)
        {
            var clip = IsGunMode ? toGunClip : toPunchClip;
            if (clip != null) audioSource.PlayOneShot(clip, volume);
        }
        ModeChanged?.Invoke(Mode);
    }

    private void Apply()
    {
        if (gunModel != null)
        {
            gunModel.SetActive(IsGunMode);
            if (IsGunMode) { drawTimer = drawTime; gunModel.transform.localScale = gunModelScale * 0.5f; }
        }
        if (IsGunMode && player.Combo != null) player.Combo.CancelCombo();
    }
}
