using System.Collections;
using UnityEngine;

/// <summary>
/// Translucent energy wall that closes an opening. Its solid BoxCollider blocks walking, jumping and hovering;
/// the visual is one or more quads using the "Platformer/Energy Barrier" shader, whose flowing animation runs in
/// the shader. This component only drives the two runtime shader values through a MaterialPropertyBlock
/// (no material instances): _Fill (forms from the bottom up) and _Dissolve (breaks up and fades).
///
/// Lifecycle: Inactive → Raise() → Forming → Active → Dissipate() → Dissipating → Dissipated.
/// Dissipated is final: the barrier can never come back, so a finished encounter stays open.
/// The collider turns on the moment the barrier starts forming, and off only part-way through the dissipate
/// animation (<see cref="colliderOffAt"/>), once the opening is clearly breaking up.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class EnergyBarrier : MonoBehaviour
{
    public enum State { Inactive, Forming, Active, Dissipating, Dissipated }

    [Tooltip("Active from the start of the level (for example the locked exit of an arena).")]
    [SerializeField] private bool startActive = false;
    [Tooltip("Energy surfaces (quads with the Energy Barrier material).")]
    [SerializeField] private Renderer[] surfaces = System.Array.Empty<Renderer>();

    [Header("Timing")]
    [SerializeField, Range(0.05f, 3f)] private float formDuration = 0.7f;
    [SerializeField, Range(0.05f, 3f)] private float dissipateDuration = 1.1f;
    [Tooltip("Fraction of the dissipate animation after which the collider turns off.")]
    [SerializeField, Range(0f, 1f)] private float colliderOffAt = 0.55f;

    [Header("Effects (optional)")]
    [Tooltip("Particle system used for bursts (emission off; particles are emitted from script).")]
    [SerializeField] private ParticleSystem sparks;
    [SerializeField, Range(0, 200)] private int raiseBurst = 40;
    [SerializeField, Range(0, 300)] private int dissipateBurst = 120;
    [SerializeField] private Color sparkColor = new Color(0.45f, 0.9f, 1f, 1f);
    [Tooltip("Optional light that glows while the barrier stands.")]
    [SerializeField] private Light glowLight;

    [Header("Audio (optional)")]
    [Tooltip("Looping hum while the barrier stands (3D source on the barrier).")]
    [SerializeField] private AudioSource humSource;
    [Tooltip("One-shot source for raise / dissipate sounds.")]
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioClip raiseClip;
    [SerializeField, Range(0.5f, 2f)] private float raisePitch = 1.25f;
    [SerializeField] private AudioClip dissipateClip;
    [SerializeField, Range(0.5f, 2f)] private float dissipatePitch = 0.8f;

    [Header("Debug (read-only)")]
    [SerializeField, ReadOnly] private State state = State.Inactive;

    private static readonly int FillId = Shader.PropertyToID("_Fill");
    private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");

    private BoxCollider blocker;
    private MaterialPropertyBlock block;
    private Coroutine running;
    private float lightIntensity;
    private float humVolume;

    public State CurrentState => state;
    /// <summary>True while the barrier blocks the way (forming or standing).</summary>
    public bool IsBlocking => state == State.Forming || state == State.Active;

    private void Awake()
    {
        blocker = GetComponent<BoxCollider>();
        blocker.isTrigger = false;
        block = new MaterialPropertyBlock();
        if (glowLight != null) lightIntensity = glowLight.intensity;
        if (humSource != null) humVolume = humSource.volume;

        if (startActive) SetActiveInstant();
        else SetHidden();
    }

    /// <summary>Forms the barrier (encounter start). Ignored if it already stands or has dissipated for good.</summary>
    public void Raise()
    {
        if (state != State.Inactive) return;
        Restart(RaiseRoutine());
    }

    /// <summary>Breaks the barrier up for good (encounter complete).</summary>
    public void Dissipate()
    {
        if (state == State.Dissipating || state == State.Dissipated) return;
        if (state == State.Inactive)
        {
            state = State.Dissipated; // never raised: just make sure it can't come back
            return;
        }
        Restart(DissipateRoutine());
    }

    /// <summary>Back to the state the level started with (standing if Start Active, otherwise down), at once and silently.</summary>
    public void ResetToInitial()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        if (humSource != null) humSource.volume = humVolume;
        if (startActive) SetActiveInstant();
        else SetHidden();
    }

    private void Restart(IEnumerator routine)
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(routine);
    }

    private IEnumerator RaiseRoutine()
    {
        state = State.Forming;
        blocker.enabled = true; // block at once; the encounter trigger keeps the player well clear of the line
        SetSurfacesVisible(true);
        Emit(raiseBurst);
        PlayOneShot(raiseClip, raisePitch);
        StartHum();

        for (float t = 0f; t < formDuration; t += Time.deltaTime)
        {
            float k = t / formDuration;
            Apply(1f - (1f - k) * (1f - k), 0f); // ease-out sweep from the floor up
            SetLight(k);
            yield return null;
        }
        Apply(1f, 0f);
        SetLight(1f);
        state = State.Active;
        running = null;
    }

    private IEnumerator DissipateRoutine()
    {
        state = State.Dissipating;
        Emit(dissipateBurst);
        PlayOneShot(dissipateClip, dissipatePitch);

        for (float t = 0f; t < dissipateDuration; t += Time.deltaTime)
        {
            float k = t / dissipateDuration;
            Apply(1f, k);
            SetLight(1f - k);
            if (humSource != null) humSource.volume = humVolume * (1f - k);
            if (k >= colliderOffAt) blocker.enabled = false;
            yield return null;
        }
        blocker.enabled = false;
        SetSurfacesVisible(false);
        SetLight(0f);
        if (humSource != null) humSource.Stop();
        state = State.Dissipated;
        running = null;
    }

    private void SetActiveInstant()
    {
        state = State.Active;
        blocker.enabled = true;
        SetSurfacesVisible(true);
        Apply(1f, 0f);
        SetLight(1f);
        StartHum();
    }

    private void SetHidden()
    {
        state = State.Inactive;
        blocker.enabled = false;
        SetSurfacesVisible(false);
        SetLight(0f);
        if (humSource != null) humSource.Stop();
    }

    private void Apply(float fill, float dissolve)
    {
        foreach (var r in surfaces)
        {
            if (r == null) continue;
            r.GetPropertyBlock(block);
            block.SetFloat(FillId, fill);
            block.SetFloat(DissolveId, dissolve);
            r.SetPropertyBlock(block);
        }
    }

    private void SetSurfacesVisible(bool visible)
    {
        foreach (var r in surfaces) if (r != null) r.enabled = visible;
    }

    private void SetLight(float k)
    {
        if (glowLight == null) return;
        glowLight.intensity = lightIntensity * k;
        glowLight.enabled = k > 0.001f;
    }

    private void StartHum()
    {
        if (humSource == null || humSource.clip == null) return;
        humSource.volume = humVolume;
        humSource.loop = true;
        if (!humSource.isPlaying) humSource.Play();
    }

    private void PlayOneShot(AudioClip clip, float pitch)
    {
        if (sfxSource == null || clip == null) return;
        sfxSource.pitch = pitch;
        sfxSource.PlayOneShot(clip);
    }

    /// <summary>Sparks spread over the barrier surface, drifting up and outwards.</summary>
    private void Emit(int count)
    {
        if (sparks == null || count <= 0) return;
        Vector3 size = blocker.size;
        for (int i = 0; i < count; i++)
        {
            Vector3 local = blocker.center + new Vector3(
                (Random.value - 0.5f) * size.x, (Random.value - 0.5f) * size.y, (Random.value - 0.5f) * size.z);
            Vector3 velocity = transform.TransformDirection(new Vector3(0f, Random.Range(0.4f, 1.6f), (Random.value - 0.5f) * 2f));
            var p = new ParticleSystem.EmitParams
            {
                position = transform.TransformPoint(local),
                velocity = velocity,
                startSize = Random.Range(0.05f, 0.14f),
                startLifetime = Random.Range(0.5f, 1.2f),
                startColor = sparkColor,
            };
            sparks.Emit(p, 1);
        }
    }

    private void OnDrawGizmos()
    {
        var box = GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(0.3f, 0.85f, 1f, 0.5f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(box.center, box.size);
    }
}
