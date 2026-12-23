using System.Collections;
using UnityEngine;

/// <summary>
/// The final escape: when the player walks through the half-open exit door into the light (this trigger),
/// gameplay input is taken away (<see cref="GameStateManager.BeginCinematic"/>), the robot keeps drifting forward
/// into the glow, the door lights flare up while the screen burns to white, and after a short hold the results
/// screen opens (<see cref="GameStateManager.CompleteLevel"/>) on top of the white, with the level's
/// "ESCAPED" text. With Continue To Next Level on, the story goes straight on instead: the next level loads
/// (<see cref="GameStateManager.LoadNextLevel"/>) and its story intro picks up where this level ends.
/// Locked until every required encounter is complete; reaching it early shows feedback instead.
/// A kinematic Rigidbody is expected on the same object so CharacterController entry always raises trigger events.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class EscapeEnding : MonoBehaviour
{
    [Tooltip("Found automatically if empty.")]
    [SerializeField] private GameStateManager game;
    [SerializeField] private EncounterController[] requiredEncounters = System.Array.Empty<EncounterController>();

    [Header("Locked feedback (optional)")]
    [SerializeField] private ObjectiveDisplay feedback;
    [SerializeField] private string lockedTitle = "EXIT LOCKED";
    [SerializeField] private string lockedSubtitle = "Secure every area first";

    [Header("Cinematic")]
    [Tooltip("Full-screen white overlay (alpha 0 at start).")]
    [SerializeField] private CanvasGroup whiteout;
    [Tooltip("Seconds for the screen to burn to white.")]
    [SerializeField, Range(0.2f, 6f)] private float brightenDuration = 2.2f;
    [Tooltip("Seconds of full white before the results screen.")]
    [SerializeField, Range(0f, 3f)] private float holdDuration = 0.5f;
    [Tooltip("Lights that flare up during the ending (their intensity is multiplied up to Light Boost).")]
    [SerializeField] private Light[] flareLights = System.Array.Empty<Light>();
    [SerializeField, Range(1f, 10f)] private float lightBoost = 3f;
    [Tooltip("Speed (m/s) the robot keeps walking into the light during the ending. 0 = stands still.")]
    [SerializeField, Range(0f, 4f)] private float driftSpeed = 1.2f;
    [Tooltip("Direction of the drift (world). Usually the door's forward, out of the facility.")]
    [SerializeField] private Vector3 driftDirection = Vector3.forward;
    [SerializeField] private AudioSource swell;

    [Header("After the ending")]
    [Tooltip("Off: the results screen opens on the white (Next Level / Replay / Main Menu). On: no results screen, the " +
             "next level loads straight away (a story chain: the lab's escape runs on into the forest's intro). Falls back " +
             "to the results screen when the level has no next level.")]
    [SerializeField] private bool continueToNextLevel;

    private bool started;
    private bool lockedShown;

    public bool IsUnlocked
    {
        get
        {
            foreach (var e in requiredEncounters) if (e != null && !e.IsComplete) return false;
            return true;
        }
    }

    private void Awake()
    {
        if (game == null) game = FindAnyObjectByType<GameStateManager>();
        var box = GetComponent<BoxCollider>();
        if (!box.isTrigger) box.isTrigger = true;
        if (whiteout != null)
        {
            whiteout.alpha = 0f;
            whiteout.blocksRaycasts = whiteout.interactable = false;
        }
    }

    private void OnTriggerEnter(Collider other) => TryEscape(other);
    // Stay as well as Enter: if the exit was locked on entry, standing in it after the last kill still counts.
    private void OnTriggerStay(Collider other) => TryEscape(other);

    private void TryEscape(Collider other)
    {
        if (started || game == null || game.State != GameState.Playing) return;
        var player = other.GetComponentInParent<PlayerController>();
        if (player == null || player.IsDead) return;
        if (!IsUnlocked)
        {
            if (!lockedShown && feedback != null) feedback.ShowTimed(lockedTitle, lockedSubtitle, 2.5f);
            lockedShown = true;
            return;
        }
        if (!game.BeginCinematic()) return;
        started = true;
        StartCoroutine(Cinematic(player));
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.GetComponentInParent<PlayerController>() != null) lockedShown = false;
    }

    private IEnumerator Cinematic(PlayerController player)
    {
        if (swell != null) swell.Play();
        var cc = player.GetComponent<CharacterController>();
        var baseIntensity = new float[flareLights.Length];
        for (int i = 0; i < flareLights.Length; i++) if (flareLights[i] != null) baseIntensity[i] = flareLights[i].intensity;
        Vector3 drift = new Vector3(driftDirection.x, 0f, driftDirection.z).normalized * driftSpeed;
        if (drift.sqrMagnitude > 0f) player.transform.rotation = Quaternion.LookRotation(drift.normalized, Vector3.up);

        for (float t = 0f; t < brightenDuration; t += Time.deltaTime)
        {
            float k = t / brightenDuration;
            float eased = k * k; // slow start, burning out at the end
            if (whiteout != null) whiteout.alpha = eased;
            for (int i = 0; i < flareLights.Length; i++)
                if (flareLights[i] != null) flareLights[i].intensity = baseIntensity[i] * Mathf.Lerp(1f, lightBoost, k);
            if (cc != null && cc.enabled && drift.sqrMagnitude > 0f) cc.Move(drift * Time.deltaTime);
            yield return null;
        }
        if (whiteout != null) whiteout.alpha = 1f;
        if (holdDuration > 0f) yield return new WaitForSeconds(holdDuration);
        if (continueToNextLevel && game.HasNextLevel) game.LoadNextLevel();
        if (!SceneLoader.IsLoading) game.CompleteLevel(); // no next level, or it could not load: show the results
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(1f, 1f, 0.85f, 0.5f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
