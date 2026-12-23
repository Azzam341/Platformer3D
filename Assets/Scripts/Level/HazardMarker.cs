using UnityEngine;

/// <summary>
/// A floating, see-through red skull that marks a fall hazard (pit). It turns to face the camera around the
/// vertical axis, bobs gently and pulses its opacity so it reads as a warning without hiding the platforms.
/// Purely visual: no collider. The first warning text is given by the tutorial (TutorialPrompts hint step).
/// </summary>
public class HazardMarker : MonoBehaviour
{
    [Tooltip("Renderer showing the skull (a quad with the HazardSkull material). Defaults to this object's renderer.")]
    [SerializeField] private Renderer target;
    [SerializeField] private Color color = new Color(1f, 0.12f, 0.1f, 0.55f);
    [Tooltip("How much the opacity pulses (0 = steady).")]
    [SerializeField, Range(0f, 1f)] private float pulseAmount = 0.35f;
    [SerializeField, Range(0.1f, 6f)] private float pulseSpeed = 2.2f;
    [SerializeField, Range(0f, 1f)] private float bobHeight = 0.15f;
    [SerializeField, Range(0.1f, 4f)] private float bobSpeed = 1.1f;
    [SerializeField] private bool faceCamera = true;

    private MaterialPropertyBlock block;
    private Vector3 basePosition;
    private float phase;
    private Camera cam;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        if (target == null) target = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        basePosition = transform.position;
        phase = (transform.position.x * 0.37f + transform.position.z * 0.21f) % 6.28f; // neighbours don't pulse in sync
    }

    private void LateUpdate()
    {
        float t = Time.time + phase;
        transform.position = basePosition + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobHeight);

        if (faceCamera)
        {
            if (cam == null) cam = Camera.main;
            if (cam != null)
            {
                Vector3 away = transform.position - cam.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }
        }

        if (target == null) return;
        var c = color;
        c.a = color.a * (1f - pulseAmount * 0.5f * (1f + Mathf.Sin(t * pulseSpeed)));
        block ??= new MaterialPropertyBlock(); // lost when scripts reload in the Editor
        target.GetPropertyBlock(block);
        block.SetColor(BaseColorId, c);
        target.SetPropertyBlock(block);
    }
}
