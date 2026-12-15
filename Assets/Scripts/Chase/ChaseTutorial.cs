using UnityEngine;

/// <summary>
/// Contextual motorcycle tutorials, one at a time, each when its mechanic becomes relevant, in the HUD's prompt box
/// (above the road), with the controls of the device in use (the same bindings as on foot: Move and Jump):
///   1. Steer — after the adjustment period, on a clear stretch; done once the rider has steered both ways
///      (or after a few seconds).
///   2. Jump — when the tutorial log lying across the road comes into view; done on the first jump or once past it.
///   3. Evade — when the first walker on the road comes into view; done once past it.
///   4. Shoot (2026-12-15) — when a wall of walkers blocking the whole road comes into view: fire the bike's blaster
///      (the Attack input) to blast a way through (jumping over also works); done once past it.
/// Later, one-time hints introduce the first bat, roadside turret and ravine, and the blaster's first overheat.
/// Nothing pauses the ride and no prompt repeats. Positions of the tutorial obstacles come from the
/// <see cref="ChaseDirector"/>.
/// </summary>
public class ChaseTutorial : MonoBehaviour
{
    [SerializeField] private ChaseHUD hud;
    [SerializeField] private BikeController bike;
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private BikeBlaster blaster;
    [Tooltip("Seconds the steering prompt stays at most.")]
    [SerializeField, Range(2f, 15f)] private float steerMaxTime = 7f;
    [Tooltip("Show a prompt when its obstacle is this far ahead (m).")]
    [SerializeField, Range(20f, 120f)] private float showAhead = 70f;

    private enum Step { Idle, Steer, WaitJump, Jump, WaitEvade, Evade, WaitShoot, Shoot, Done }
    private Step step = Step.Idle;
    private float stepStart;
    private bool steeredLeft, steeredRight;
    private float jumpObstacleAbs = float.NaN, evadeObstacleAbs = float.NaN, shootObstacleAbs = float.NaN;
    private bool batHintShown, gapHintShown, turretHintShown, overheatHintShown, shotPraised;

    public bool Finished => step == Step.Done;

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (blaster == null) blaster = FindAnyObjectByType<BikeBlaster>();
    }

    private void OnEnable()
    {
        if (blaster == null) return;
        blaster.Downed += OnDowned;
        blaster.OverheatChanged += OnOverheat;
    }

    private void OnDisable()
    {
        if (blaster == null) return;
        blaster.Downed -= OnDowned;
        blaster.OverheatChanged -= OnOverheat;
    }

    /// <summary>Absolute distances of the tutorial log, walker and walker wall (set by the director's plan).</summary>
    public void SetObstacles(float jumpLogAbs, float evadeWalkerAbs, float shootWallAbs)
    {
        jumpObstacleAbs = jumpLogAbs;
        evadeObstacleAbs = evadeWalkerAbs;
        shootObstacleAbs = shootWallAbs;
    }

    /// <summary>Starts with the steering prompt (called when the adjustment period ends).</summary>
    public void Begin()
    {
        if (step != Step.Idle) return;
        Enter(Step.Steer);
        hud.ShowPrompt(Line(Key(SteerKeys()), "Steer"));
    }

    /// <summary>
    /// A run resumed from a checkpoint: the lessons all lie before the first checkpoint, so they are skipped. The later
    /// one-time hints (first bat, turret, ravine, overheat) still show when their threat appears.
    /// </summary>
    public void SkipLessons()
    {
        if (step == Step.Idle) Enter(Step.Done);
    }

    private void Enter(Step s) { step = s; stepStart = Time.time; }

    private void Update()
    {
        if (bike == null || hud == null || step == Step.Idle || step == Step.Done) return;
        if (bike.CurrentMode == BikeController.Mode.Crashed) { hud.HidePrompt(); Enter(Step.Done); return; }
        float abs = ChaseWorld.Absolute(bike.transform.position.z);
        float t = Time.time - stepStart;
        switch (step)
        {
            case Step.Steer:
                if (bike.SteerInput < -0.5f) steeredLeft = true;
                if (bike.SteerInput > 0.5f) steeredRight = true;
                if ((steeredLeft && steeredRight && t > 2f) || t > steerMaxTime) { hud.HidePrompt(); Enter(Step.WaitJump); }
                break;
            case Step.WaitJump:
                if (!float.IsNaN(jumpObstacleAbs) && jumpObstacleAbs - abs <= showAhead)
                {
                    hud.ShowPrompt(Line(Key(JumpKey()), "Jump over the log"));
                    bike.Jump.Jumped += OnJumped;
                    Enter(Step.Jump);
                }
                break;
            case Step.Jump:
                if (abs > jumpObstacleAbs + 6f) FinishJump();
                break;
            case Step.WaitEvade:
                if (!float.IsNaN(evadeObstacleAbs) && evadeObstacleAbs - abs <= showAhead && t > 1.5f)
                {
                    hud.ShowPrompt("Avoid incoming enemies and obstacles!   " + Key(SteerKeys()) + "steer around them");
                    Enter(Step.Evade);
                }
                break;
            case Step.Evade:
                if (abs > evadeObstacleAbs + 8f) { hud.HidePrompt(); Enter(Step.WaitShoot); }
                break;
            case Step.WaitShoot:
                if (float.IsNaN(shootObstacleAbs)) { Enter(Step.Done); break; }
                if (shootObstacleAbs - abs <= showAhead + 25f && t > 1.2f)
                {
                    hud.ShowPrompt("Road blocked!   " + Key(FireKey()) + "- fire to blast a way through");
                    Enter(Step.Shoot);
                }
                break;
            case Step.Shoot:
                if (abs > shootObstacleAbs + 8f)
                {
                    if (!shotPraised) hud.HidePrompt();
                    Enter(Step.Done);
                }
                break;
        }
    }

    private void OnJumped()
    {
        if (step != Step.Jump) return;
        // Leave the prompt up until the log is behind, but mark the lesson learnt.
        hud.ShowPrompt("Nice!   " + Key(JumpKey()) + "jumps logs and gaps", 1.6f);
        bike.Jump.Jumped -= OnJumped;
        Enter(Step.WaitEvade);
    }

    private void FinishJump()
    {
        bike.Jump.Jumped -= OnJumped;
        hud.HidePrompt();
        Enter(Step.WaitEvade);
    }

    private void OnDestroy()
    {
        if (bike != null) bike.Jump.Jumped -= OnJumped;
    }

    private void OnDowned(ChaseTarget target)
    {
        if (shotPraised || (step != Step.Shoot && step != Step.WaitShoot)) return;
        shotPraised = true;
        hud.ShowPrompt("Nice shot!   hold " + Key(FireKey()) + "to keep firing - mind the heat", 2.4f);
    }

    private void OnOverheat(bool overheated)
    {
        if (!overheated || overheatHintShown || step == Step.Idle) return;
        overheatHintShown = true;
        hud.ShowPrompt("Overheated! Ease off the trigger and it cools down.", 2.6f);
    }

    /// <summary>One-time hint for a new threat (first bat, first turret, first ravine).</summary>
    public void HintNew(ChaseDirector.RowType type)
    {
        if (step != Step.Done) return; // never over a lesson
        if ((type == ChaseDirector.RowType.Turret || type == ChaseDirector.RowType.TurretWalker) && !turretHintShown)
        {
            turretHintShown = true;
            hud.ShowPrompt("Turret ahead - weave through its shells, or " + Key(FireKey()) + "blast it!", 4f);
            return;
        }
        if (type == ChaseDirector.RowType.Bat && !batHintShown)
        {
            batHintShown = true;
            hud.ShowPrompt("Bats screech, then swoop across the road - steer out of their line!", 4f);
        }
        else if (type == ChaseDirector.RowType.Gap && !gapHintShown)
        {
            gapHintShown = true;
            hud.ShowPrompt("The road breaks ahead - " + Key(JumpKey()) + "jump the ravine!", 4f);
        }
    }

    // ---------------------------------------------------------------- device-adaptive controls

    private PlayerInputHandler.InputScheme Scheme => input != null ? input.ActiveScheme : PlayerInputHandler.InputScheme.KeyboardMouse;

    private string SteerKeys() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "Left Stick",
        PlayerInputHandler.InputScheme.Touch => "Joystick",
        _ => "A / D or Arrow Keys",
    };

    private string JumpKey() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "A",
        PlayerInputHandler.InputScheme.Touch => "JUMP",
        _ => "Space",
    };

    private string FireKey() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "X",
        PlayerInputHandler.InputScheme.Touch => "ATTACK",
        _ => "J / Left Click",
    };

    private static string Key(string k) => $"<color=#7FD8FF><b>{k}</b></color>   ";
    private static string Line(string keys, string action) => keys + "- " + action;
}
