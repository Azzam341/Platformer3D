using UnityEngine;

/// <summary>
/// The robot riding the motorcycle. Its seated base pose is baked into the bones by the builder (the Animator is off);
/// every LateUpdate the rig puts that pose back, leans the upper body into turns (a little more than the bike, head
/// kept nearly level), tucks forward in the air, and then solves two-bone IK so the hands stay on the grips and the
/// feet on the pegs whatever the body does. <see cref="Lean"/> and <see cref="Tuck"/> are set by <see cref="BikeVisual"/>.
/// </summary>
public class RiderRig : MonoBehaviour
{
    [Header("Targets on the bike")]
    [SerializeField] private Transform gripLeft;
    [SerializeField] private Transform gripRight;
    [SerializeField] private Transform pegLeft;
    [SerializeField] private Transform pegRight;

    [Header("Body")]
    [Tooltip("Extra sideways lean of the upper body at full lean (degrees), on top of the bike's roll.")]
    [SerializeField, Range(0f, 30f)] private float bodyLean = 10f;
    [Tooltip("How much of the roll the head cancels (0 = rolls with the body, 1 = stays level).")]
    [SerializeField, Range(0f, 1f)] private float headLevelling = 0.6f;
    [Tooltip("Forward bend in the air (degrees).")]
    [SerializeField, Range(0f, 30f)] private float tuckBend = 14f;

    /// <summary>-1 (leaning left) .. 1 (right).</summary>
    public float Lean { get; set; }
    /// <summary>0 (seated) .. 1 (tucked, in the air).</summary>
    public float Tuck { get; set; }
    /// <summary>0 = right foot on its peg .. 1 = at <see cref="RightFootPoint"/> (skimming the road in the ending's slide).</summary>
    public float RightFootDown { get; set; }
    /// <summary>World point the right foot reaches for.</summary>
    public Vector3 RightFootPoint { get; set; }

    private Transform spine, spine1, spine2, neck, head;
    private Transform armL, foreArmL, handL, armR, foreArmR, handR;
    private Transform upLegL, legL, footL, upLegR, legR, footR;
    private Transform[] restored;
    private Quaternion[] baseRotations;

    private void Awake() => Init();

    private void Init()
    {
        if (restored != null) return;
        var anim = GetComponentInChildren<Animator>();
        if (anim != null) anim.enabled = false; // the pose is baked; IK drives the limbs
        spine = Bone("Spine"); spine1 = Bone("Spine1"); spine2 = Bone("Spine2"); neck = Bone("Neck"); head = Bone("Head");
        armL = Bone("LeftArm"); foreArmL = Bone("LeftForeArm"); handL = Bone("LeftHand");
        armR = Bone("RightArm"); foreArmR = Bone("RightForeArm"); handR = Bone("RightHand");
        upLegL = Bone("LeftUpLeg"); legL = Bone("LeftLeg"); footL = Bone("LeftFoot");
        upLegR = Bone("RightUpLeg"); legR = Bone("RightLeg"); footR = Bone("RightFoot");
        restored = new[] { spine, spine1, spine2, neck, head, armL, foreArmL, handL, armR, foreArmR, handR, upLegL, legL, footL, upLegR, legR, footR };
        baseRotations = new Quaternion[restored.Length];
        for (int i = 0; i < restored.Length; i++) if (restored[i] != null) baseRotations[i] = restored[i].localRotation;
    }

    private Transform Bone(string name)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == "mixamorig:" + name || t.name == name) return t;
        return null;
    }

    private void LateUpdate() => ApplyPose();

    /// <summary>Puts the rider on the bike for this frame (also used by the editor's comic studio, outside Play Mode).</summary>
    public void ApplyPose()
    {
        Init();
        for (int i = 0; i < restored.Length; i++) if (restored[i] != null) restored[i].localRotation = baseRotations[i];

        // Upper body: hang into the turn and tuck in the air (spread over the spine bones).
        float lean = Mathf.Clamp(Lean, -1f, 1f) * bodyLean;
        float tuck = Mathf.Clamp01(Tuck) * tuckBend;
        if (spine != null) spine.rotation = Quaternion.AngleAxis(-lean * 0.35f, transform.forward) * Quaternion.AngleAxis(tuck * 0.5f, transform.right) * spine.rotation;
        if (spine1 != null) spine1.rotation = Quaternion.AngleAxis(-lean * 0.35f, transform.forward) * Quaternion.AngleAxis(tuck * 0.3f, transform.right) * spine1.rotation;
        if (spine2 != null) spine2.rotation = Quaternion.AngleAxis(-lean * 0.3f, transform.forward) * Quaternion.AngleAxis(tuck * 0.2f, transform.right) * spine2.rotation;
        if (head != null)
        {
            // Keep the head nearer the horizon than the body (riders look along the road).
            Vector3 headUp = head.up;
            Vector3 level = Vector3.ProjectOnPlane(Vector3.up, transform.forward).normalized;
            Quaternion fix = Quaternion.FromToRotation(Vector3.ProjectOnPlane(headUp, transform.forward), level);
            head.rotation = Quaternion.Slerp(Quaternion.identity, fix, headLevelling) * head.rotation;
        }

        Vector3 f = transform.forward, u = transform.up, r = transform.right;
        if (gripLeft != null) TwoBoneIK.Solve(armL, foreArmL, handL, gripLeft.position, -u * 0.5f - r * 0.6f - f * 0.3f);
        if (gripRight != null) TwoBoneIK.Solve(armR, foreArmR, handR, gripRight.position, -u * 0.5f + r * 0.6f - f * 0.3f);
        if (pegLeft != null) TwoBoneIK.Solve(upLegL, legL, footL, pegLeft.position, f + u * 0.3f - r * 0.3f);
        if (pegRight != null)
        {
            Vector3 foot = RightFootDown > 0f ? Vector3.Lerp(pegRight.position, RightFootPoint, RightFootDown) : pegRight.position;
            TwoBoneIK.Solve(upLegR, legR, footR, foot, f + u * 0.3f + r * 0.3f);
        }
    }
}
