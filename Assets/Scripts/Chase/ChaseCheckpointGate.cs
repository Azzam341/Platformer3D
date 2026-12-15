using TMPro;
using UnityEngine;

/// <summary>
/// A checkpoint gate over the chase road (pooled by <see cref="ChaseDirector"/>): two posts and a crossbar with light
/// strips, a "CHECKPOINT" sign with its distance and a glowing line across the road. The lights are cyan until the
/// bike passes, then pulse and stay green. Purely visual: no colliders, the director decides when a checkpoint counts.
/// </summary>
public class ChaseCheckpointGate : MonoBehaviour
{
    [SerializeField] private Renderer[] lights = new Renderer[0];
    [SerializeField] private TMP_Text label;
    [Tooltip("Light strip colour (HDR, on the Unlit light material) before and after the bike passes.")]
    [SerializeField, ColorUsage(false, true)] private Color idleLight = new Color(0.7f, 1.7f, 2f, 1f);
    [SerializeField, ColorUsage(false, true)] private Color reachedLight = new Color(0.3f, 1.8f, 0.55f, 1f);
    [SerializeField] private Color idleText = new Color(0.55f, 0.9f, 1f);
    [SerializeField] private Color reachedText = new Color(0.55f, 1f, 0.65f);
    [Tooltip("Seconds of the bright pulse when the bike passes.")]
    [SerializeField, Range(0f, 3f)] private float pulseTime = 1f;

    private static readonly int ColorId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock block;
    private float pulseLeft;
    private bool reached;

    private void Awake() => block = new MaterialPropertyBlock();

    /// <summary>Sets the sign's distance and whether this checkpoint was already reached in the run.</summary>
    public void Configure(float metres, bool alreadyReached)
    {
        if (label != null) label.text = $"CHECKPOINT  {metres:0} M";
        reached = alreadyReached;
        pulseLeft = 0f;
        Apply(1f);
    }

    /// <summary>The bike rode through: pulse, then stay lit green.</summary>
    public void MarkReached()
    {
        reached = true;
        pulseLeft = pulseTime;
        Apply(3f);
    }

    private void Update()
    {
        if (pulseLeft <= 0f) return;
        pulseLeft -= Time.deltaTime;
        float k = pulseTime > 0f ? Mathf.Clamp01(pulseLeft / pulseTime) : 0f;
        Apply(1f + 2f * k * (0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 18f))));
    }

    private void Apply(float boost)
    {
        if (block == null) block = new MaterialPropertyBlock();
        Color c = (reached ? reachedLight : idleLight) * boost;
        foreach (var r in lights)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetColor(ColorId, c);
            r.SetPropertyBlock(block);
        }
        if (label != null) label.color = reached ? reachedText : idleText;
    }
}
