using UnityEngine;

/// <summary>
/// The motorcycle lessons, one at a time on the almost clear first 750 m, in the HUD's prompt box (above the road), with
/// the controls of the device in use:
///   1. Steer (from the start; a half log to steer around follows)   2. Jump (a log across the whole road)
///   3. The danger meter (the giant comes closer)                    4. Boost (pull away from it again)
///   5. Brake (the giant gains)                                      6. Wheelie (just for style)
///   7. Shoot (a wall of walkers across the road)
/// Each prompt appears at its place on the road and goes once the rider has done it, or once its stretch is over: nothing
/// pauses the ride and nothing repeats. Later, one-time hints introduce the first bat, turret, ravine and overheat, and
/// the giant's charges call for the boost.
/// </summary>
public class ChaseTutorial : MonoBehaviour
{
    [SerializeField] private ChaseHUD hud;
    [SerializeField] private BikeController bike;
    [SerializeField] private PlayerInputHandler input;
    [SerializeField] private BikeBlaster blaster;
    [SerializeField] private PursuerController pursuer;
    [Tooltip("How close the giant comes for the danger meter lesson (m).")]
    [SerializeField, Range(3f, 8f)] private float lessonSurge = 5.2f;

    /// <summary>The log and the walker wall of the lessons (absolute metres; part of the director's plan).</summary>
    public const float JumpLogAt = 250f, WallAt = 745f;

    private enum Step { Idle, Steer, Jump, Danger, Boost, Brake, Wheelie, Shoot, Done }

    // Where each lesson's prompt appears and where it goes at the latest (absolute metres), in Step order from Steer.
    private static readonly (Step step, float from, float to)[] Lessons =
    {
        (Step.Steer, 0f, 130f), (Step.Jump, 165f, JumpLogAt + 5f), (Step.Danger, 275f, 338f), (Step.Boost, 345f, 445f),
        (Step.Brake, 460f, 548f), (Step.Wheelie, 585f, 662f), (Step.Shoot, 672f, WallAt + 8f),
    };

    private Step step = Step.Idle;
    private int lesson = -1;          // index in Lessons
    private bool showing, learnt;
    private float learntAt, practised;
    private bool steeredLeft, steeredRight, jumped;
    private bool batHintShown, gapHintShown, turretHintShown, overheatHintShown, shotPraised;
    private PlayerInputHandler.InputScheme shownScheme;

    public bool Finished => step == Step.Done;

    private void Awake()
    {
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (bike == null) bike = FindAnyObjectByType<BikeController>();
        if (blaster == null) blaster = FindAnyObjectByType<BikeBlaster>();
        if (pursuer == null) pursuer = FindAnyObjectByType<PursuerController>();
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

    /// <summary>Starts the lessons (called when the adjustment period ends).</summary>
    public void Begin()
    {
        if (step != Step.Idle) return;
        bike.Jump.Jumped += OnJumped;
        Next();
    }

    private void Next()
    {
        lesson++;
        showing = learnt = false;
        practised = 0f;
        step = lesson < Lessons.Length ? Lessons[lesson].step : Step.Done;
    }

    /// <summary>
    /// A run resumed from a checkpoint: the lessons all lie before the first checkpoint, so they are skipped. The later
    /// one-time hints (first bat, turret, ravine, overheat) still show when their threat appears.
    /// </summary>
    public void SkipLessons()
    {
        if (step == Step.Idle) step = Step.Done;
    }

    private void Update()
    {
        if (bike == null || hud == null || step == Step.Idle || step == Step.Done) return;
        if (bike.CurrentMode != BikeController.Mode.Riding) { hud.HidePrompt(); step = Step.Done; return; }
        float abs = ChaseWorld.Absolute(bike.transform.position.z);
        var (_, from, to) = Lessons[lesson];
        if (abs < from) return;
        if (abs >= to)
        {
            if (!learnt) hud.HidePrompt();
            Next();
            return;
        }
        if (!showing)
        {
            showing = true;
            steeredLeft = steeredRight = jumped = false;
            if (step == Step.Danger && pursuer != null) pursuer.Surge(lessonSurge, 1.5f);
            if (step == Step.Boost) bike.RefillBoost();
        }
        if (learnt) return;
        // The text follows a change of device while the prompt is up.
        if (!hud.PromptVisible || shownScheme != Scheme) { shownScheme = Scheme; hud.ShowPrompt(Text(step)); }

        float dt = Time.deltaTime;
        switch (step)
        {
            case Step.Steer:
                steeredLeft |= bike.SteerInput < -0.5f;
                steeredRight |= bike.SteerInput > 0.5f;
                if (steeredLeft && steeredRight && abs > 90f) Learnt(null);
                break;
            case Step.Jump:
                if (jumped) Learnt("Nice!   " + Key(JumpKey()) + "jumps logs and ravines");
                break;
            case Step.Boost:
                if (bike.Boosting) practised += dt;
                if (practised > 0.8f) Learnt("Good! The boost drains while you hold it, and refills when you let go");
                break;
            case Step.Brake:
                if (bike.Braking) practised += dt;
                if (practised > 0.6f) Learnt("Good for tight spots, but brake too long and the giant has you");
                break;
            case Step.Wheelie:
                if (bike.WheelieHeld) practised += dt;
                if (practised > 0.7f) Learnt("Style!");
                break;
        }
    }

    private void Learnt(string praise)
    {
        learnt = true;
        if (praise == null) hud.HidePrompt();
        else hud.ShowPrompt(praise, praise.Length < 12 ? 1f : 2.2f);
    }

    private string Text(Step s) => s switch
    {
        Step.Steer => Line(Key(SteerKeys()), "steer. Go round logs, rocks and enemies"),
        Step.Jump => Line(Key(JumpKey()), "jump over the log"),
        Step.Danger => $"<color=#FF8060><b>DANGER</b></color> shows how close the giant is. Never let it fill up!",
        Step.Boost => "Get away from it!   " + Line("hold " + Key(BoostKey()), "boost"),
        Step.Brake => Line("hold " + Key(BrakeKey()), "brake. The giant catches up while you do"),
        Step.Wheelie => Line("hold " + Key(WheelieKey()), "wheelie, just because you can"),
        Step.Shoot => "Road blocked!   " + Line(Key(FireKey()), "fire to blast a way through"),
        _ => "",
    };

    private void OnJumped() => jumped = true;

    private void OnDestroy()
    {
        if (bike != null) bike.Jump.Jumped -= OnJumped;
    }

    private void OnDowned(ChaseTarget target)
    {
        if (shotPraised || step != Step.Shoot || !showing) return;
        shotPraised = true;
        learnt = true;
        hud.ShowPrompt("Nice shot!   hold " + Key(FireKey()) + "to keep firing - mind the heat", 2.4f);
    }

    /// <summary>The giant charges on a clear stretch: call for the boost.</summary>
    public void HintSurge()
    {
        if (step == Step.Done) hud.ShowPrompt("The giant is charging!   " + Line("hold " + Key(BoostKey()), "BOOST!"), 3f);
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

    private string BoostKey() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "LB",
        PlayerInputHandler.InputScheme.Touch => "BOOST",
        _ => "Left Shift",
    };

    private string BrakeKey() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "LT",
        PlayerInputHandler.InputScheme.Touch => "BRAKE",
        _ => "Left Ctrl",
    };

    private string WheelieKey() => Scheme switch
    {
        PlayerInputHandler.InputScheme.Gamepad => "Left Stick back",
        PlayerInputHandler.InputScheme.Touch => "WHEELIE",
        _ => "S",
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
