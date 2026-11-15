using UnityEngine;

/// <summary>
/// Keeps a world-space UI element (e.g. an enemy health bar) facing the camera and upright,
/// regardless of how its parent rotates. Optionally keeps a fixed world-space offset from the parent.
/// </summary>
public class Billboard : MonoBehaviour
{
    [Tooltip("Camera to face. Defaults to Camera.main.")]
    [SerializeField] private Camera targetCamera;
    [Tooltip("Keep this world-space offset above the parent instead of rotating with it.")]
    [SerializeField] private bool lockWorldOffset = true;
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.2f, 0f);

    private void LateUpdate()
    {
        if (targetCamera == null) targetCamera = Camera.main;
        if (lockWorldOffset && transform.parent != null)
            transform.position = transform.parent.position + worldOffset;
        if (targetCamera == null) return;
        // Same orientation as the camera: the canvas plane stays parallel to the screen, no skew.
        transform.rotation = targetCamera.transform.rotation;
    }
}
