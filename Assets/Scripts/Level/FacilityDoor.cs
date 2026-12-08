using System.Collections;
using UnityEngine;

/// <summary>
/// Slides a door (for example the kit's Door_Vert_01) by a fixed offset when <see cref="Open"/> is called, then
/// stays open. Its colliders move with it, so the doorway clears as the door moves. Hook Open() to an event
/// such as EncounterController.onCompleted in the Inspector. Uses game time, so it waits while paused.
/// </summary>
public class FacilityDoor : MonoBehaviour
{
    [Tooltip("Transform that moves. Empty = this object.")]
    [SerializeField] private Transform door;
    [Tooltip("Local offset when fully open (for example 0, -3.45, 0 to sink into the floor).")]
    [SerializeField] private Vector3 openOffset = new Vector3(0f, -3.45f, 0f);
    [SerializeField, Range(0.1f, 5f)] private float openDuration = 1.2f;
    [Tooltip("Optional sound played when the door starts to open.")]
    [SerializeField] private AudioSource openSound;
    [Tooltip("Optional object shown only while the door is closed (for example a red 'locked' light).")]
    [SerializeField] private GameObject closedIndicator;
    [Tooltip("Optional object shown once the door opens (for example a green light).")]
    [SerializeField] private GameObject openIndicator;

    private Vector3 closedPosition;
    private bool opened;

    public bool IsOpen => opened;

    private void Awake()
    {
        if (door == null) door = transform;
        closedPosition = door.localPosition;
        SetIndicators(false);
    }

    public void Open()
    {
        if (opened) return;
        opened = true;
        SetIndicators(true);
        if (openSound != null) openSound.Play();
        StartCoroutine(Slide());
    }

    private IEnumerator Slide()
    {
        Vector3 target = closedPosition + openOffset;
        for (float t = 0f; t < openDuration; t += Time.deltaTime)
        {
            float k = t / openDuration;
            door.localPosition = Vector3.Lerp(closedPosition, target, k * k * (3f - 2f * k));
            yield return null;
        }
        door.localPosition = target;
    }

    private void SetIndicators(bool open)
    {
        if (closedIndicator != null) closedIndicator.SetActive(!open);
        if (openIndicator != null) openIndicator.SetActive(open);
    }
}
