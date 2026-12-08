using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>Small HUD notice ("CHECKPOINT · ZONE 3") shown for a moment when a room becomes the checkpoint.</summary>
public class CheckpointNotice : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private CheckpointManager checkpoints;
    [SerializeField] private CanvasGroup group;
    [SerializeField] private TMP_Text label;
    [SerializeField] private string format = "CHECKPOINT  ·  {0}";
    [SerializeField, Range(0.5f, 6f)] private float showSeconds = 2.2f;
    [SerializeField, Range(0.05f, 1f)] private float fadeSeconds = 0.3f;
    [Tooltip("Don't announce the room the level starts in.")]
    [SerializeField] private bool skipFirstRoom = true;

    private Coroutine routine;
    private bool first = true;

    private void Awake()
    {
        if (checkpoints == null) checkpoints = FindAnyObjectByType<CheckpointManager>();
        if (group == null) group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
    }

    private void OnEnable()
    {
        if (checkpoints != null) checkpoints.CheckpointChanged += OnCheckpoint;
    }

    private void OnDisable()
    {
        if (checkpoints != null) checkpoints.CheckpointChanged -= OnCheckpoint;
    }

    private void OnCheckpoint(RoomCheckpoint room)
    {
        bool wasFirst = first;
        first = false;
        if (skipFirstRoom && wasFirst && room.Order <= 1) return;
        if (label != null) label.text = string.Format(format, room.RoomName);
        if (routine != null) StopCoroutine(routine);
        routine = StartCoroutine(Show());
    }

    private IEnumerator Show()
    {
        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime) { group.alpha = t / fadeSeconds; yield return null; }
        group.alpha = 1f;
        yield return new WaitForSeconds(showSeconds);
        for (float t = 0f; t < fadeSeconds; t += Time.deltaTime) { group.alpha = 1f - t / fadeSeconds; yield return null; }
        group.alpha = 0f;
        routine = null;
    }
}
