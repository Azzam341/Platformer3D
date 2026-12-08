using System;
using UnityEngine;

/// <summary>
/// Procedural animation for the bat model (no Animator or rig needed): flapping wings in flight, hanging head-down
/// with folded wings while perched, wings swept back in the swoop, a dazed wobble with circling stars while it sits
/// on the ground (stars blink in the last quarter of the window, just before it takes off), glowing eyes before and
/// during the dive, a squash on landing and a flinch when hit.
///
/// <see cref="EnemyBat"/> sets the mode, pitch and window every frame; this script only moves child transforms
/// and eye colours, so a rigged model can replace it later without touching the AI.
/// </summary>
public class BatVisual : MonoBehaviour
{
    public enum Mode { Perched, Flying, Screech, Swoop, Grounded, Dead }

    [Header("Parts")]
    [Tooltip("Pivot at the body centre that carries everything that pitches and rolls (torso, head, wings).")]
    [SerializeField] private Transform body;
    [Tooltip("Shoulder pivots. The wing meshes extend along +X (right) and -X (left) from them.")]
    [SerializeField] private Transform wingLeft;
    [SerializeField] private Transform wingRight;
    [SerializeField] private Renderer[] eyes = Array.Empty<Renderer>();
    [Tooltip("Ring of stars shown above the head while it is dazed on the ground.")]
    [SerializeField] private Transform dizzyStars;

    [Header("Flapping")]
    [SerializeField, Range(1f, 15f)] private float flapFrequency = 5.5f;
    [SerializeField, Range(1f, 20f)] private float screechFrequency = 9f;
    [SerializeField, Range(5f, 90f)] private float flapAngle = 55f;
    [Tooltip("How quickly poses blend into each other (1/s).")]
    [SerializeField, Range(1f, 30f)] private float blendSpeed = 10f;

    [Header("Eyes (HDR emission)")]
    [SerializeField, ColorUsage(false, true)] private Color eyeCalm = new Color(1.4f, 0.18f, 0.06f);
    [SerializeField, ColorUsage(false, true)] private Color eyeAngry = new Color(7f, 0.7f, 0.2f);
    [SerializeField, ColorUsage(false, true)] private Color eyeDazed = new Color(0.3f, 0.05f, 0.02f);
    [SerializeField, ColorUsage(false, true)] private Color eyeAsleep = new Color(0.05f, 0.01f, 0f);

    /// <summary>Raised on every downstroke while flapping, with the stroke strength (0..1). Used for flap sounds.</summary>
    public event Action<float> Flapped;

    public Mode CurrentMode => mode;

    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private Mode mode = Mode.Flying;
    private float pitchTarget, pitch, windowLeft = 1f;
    private float roll, fold, frequency, amplitude, sweep, dihedral, wobble, hang;
    private Color eyeColor;
    private float phase, lastSin, flinch, squash;
    private bool snap = true;
    private Vector3 bodyBaseScale = Vector3.one;
    private MaterialPropertyBlock block;

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (body != null) bodyBaseScale = body.localScale;
    }

    public void SetMode(Mode value) => mode = value;
    /// <summary>Nose-down angle in degrees (negative = nose up).</summary>
    public void SetPitch(float degrees) => pitchTarget = degrees;
    /// <summary>Fraction of the grounded window left (1 = just landed, 0 = taking off).</summary>
    public void SetGroundedTimeLeft(float fraction) => windowLeft = fraction;
    public void Flinch() => flinch = 1f;
    public void Land() => squash = 1f;

    /// <summary>Jumps straight to the current mode's pose next frame (respawn), no blending.</summary>
    public void ResetPose()
    {
        snap = true;
        flinch = squash = 0f;
        pitch = pitchTarget = 0f;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Targets(out float tRoll, out float tFold, out float tFreq, out float tAmp, out float tSweep,
                out float tDihedral, out float tWobble, out float tHang, out Color tEye);
        float k = snap ? 1f : 1f - Mathf.Exp(-blendSpeed * dt);
        snap = false;
        roll = Mathf.Lerp(roll, tRoll, k);
        fold = Mathf.Lerp(fold, tFold, k);
        frequency = Mathf.Lerp(frequency, tFreq, k);
        amplitude = Mathf.Lerp(amplitude, tAmp, k);
        sweep = Mathf.Lerp(sweep, tSweep, k);
        dihedral = Mathf.Lerp(dihedral, tDihedral, k);
        wobble = Mathf.Lerp(wobble, tWobble, k);
        hang = Mathf.Lerp(hang, tHang, k);
        eyeColor = Color.Lerp(eyeColor, tEye, k);
        pitch = Mathf.Lerp(pitch, pitchTarget, 1f - Mathf.Exp(-12f * dt));

        // Wing beat. The downstroke (sine crossing from + to -) is where the flap sound goes.
        phase = Mathf.Repeat(phase + frequency * Mathf.PI * 2f * dt, Mathf.PI * 2f);
        float s = Mathf.Sin(phase);
        if (lastSin > 0f && s <= 0f && frequency > 2f && amplitude > 15f) Flapped?.Invoke(Mathf.Clamp01(amplitude / flapAngle));
        lastSin = s;

        float z = dihedral + s * amplitude;
        if (wingRight != null) PoseWing(wingRight, 1f, sweep, z, fold);
        if (wingLeft != null) PoseWing(wingLeft, -1f, sweep, z, fold);

        if (body != null)
        {
            float t = Time.time;
            flinch = Mathf.MoveTowards(flinch, 0f, dt * 5f);
            squash = Mathf.MoveTowards(squash, 0f, dt * 4f);
            float wobbleRoll = Mathf.Sin(t * 7f) * 12f * wobble;
            float wobbleYaw = Mathf.Sin(t * 4.3f) * 15f * wobble;
            float bodyPitch = Mathf.Lerp(pitch, 90f, hang) - flinch * 25f; // hanging = head straight down
            body.localRotation = Quaternion.Euler(bodyPitch, wobbleYaw, roll + wobbleRoll);
            // The body rises a little on each downstroke in flight.
            float lift = -s * 0.035f * Mathf.Clamp01(amplitude / flapAngle) * (1f - fold);
            body.localPosition = new Vector3(0f, lift, 0f);
            body.localScale = Vector3.Scale(bodyBaseScale, new Vector3(1f + 0.2f * squash, 1f - 0.3f * squash, 1f + 0.2f * squash));
        }

        if (eyes != null && eyes.Length > 0)
        {
            block.SetColor(EmissionColorId, eyeColor);
            foreach (var r in eyes) if (r != null) r.SetPropertyBlock(block);
        }

        if (dizzyStars != null)
        {
            bool on = mode == Mode.Grounded && (windowLeft > 0.25f || Mathf.Repeat(Time.time * 8f, 1f) > 0.45f);
            if (dizzyStars.gameObject.activeSelf != on) dizzyStars.gameObject.SetActive(on);
            if (on) dizzyStars.Rotate(0f, 240f * dt, 0f, Space.Self);
        }
    }

    /// <summary>
    /// Spread: swept back by <paramref name="sweepDegrees"/>, raised by <paramref name="liftDegrees"/> (flap + dihedral).
    /// Folded (<paramref name="fold"/> = 1): the wing swings back along the body, curls round the belly and its
    /// span shortens, like a bat's folded fingers. <paramref name="side"/>: +1 right wing, -1 left (mirrored).
    /// </summary>
    public static void PoseWing(Transform wing, float side, float sweepDegrees, float liftDegrees, float fold)
    {
        Quaternion spread = Quaternion.Euler(0f, side * sweepDegrees, 0f) * Quaternion.Euler(0f, 0f, side * liftDegrees);
        // Swing the tip back along the body (Y), then roll the wing about the body's long axis so its trailing
        // edge drapes down round the belly (Z).
        Quaternion folded = Quaternion.Euler(0f, 0f, side * 75f) * Quaternion.Euler(0f, side * 100f, 0f);
        wing.localRotation = Quaternion.Slerp(spread, folded, fold);
        wing.localScale = new Vector3(1f - 0.45f * fold, 1f, 1f);
    }

    private void Targets(out float tRoll, out float tFold, out float tFreq, out float tAmp, out float tSweep,
                         out float tDihedral, out float tWobble, out float tHang, out Color tEye)
    {
        tRoll = 0f; tFold = 0f; tFreq = flapFrequency; tAmp = flapAngle; tSweep = 8f; tDihedral = 10f;
        tWobble = 0f; tHang = 0f; tEye = eyeCalm;
        switch (mode)
        {
            case Mode.Perched:
                tFold = 1f; tFreq = 0.6f; tAmp = 3f; tSweep = 0f; tDihedral = 0f; tHang = 1f; tEye = eyeAsleep;
                break;
            case Mode.Screech:
                tFreq = screechFrequency; tAmp = flapAngle * 0.8f; tSweep = 0f; tDihedral = 15f; tEye = eyeAngry;
                break;
            case Mode.Swoop:
                tFreq = 12f; tAmp = 6f; tSweep = 40f; tDihedral = -5f; tEye = eyeAngry; // glide with a flutter
                break;
            case Mode.Grounded:
                tFreq = 1.2f; tAmp = 10f; tSweep = 15f; tDihedral = -22f; tWobble = 1f; tEye = eyeDazed; // wings drooped on the ground
                break;
            case Mode.Dead:
                tRoll = 180f; tFold = 0.35f; tFreq = 0f; tAmp = 0f; tSweep = 20f; tDihedral = -10f; tEye = Color.black;
                break;
        }
    }
}
