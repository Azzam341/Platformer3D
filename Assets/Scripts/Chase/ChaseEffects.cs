using UnityEngine;

/// <summary>
/// Shared effects for the motorcycle chase: one pair of impact particle systems (sparks and flashes, the same look as
/// the punch and blaster hits, <see cref="PlayerAttackEffects"/>) and a small round-robin set of 3D sound sources, so
/// the blaster, the roadside turrets and their shells spawn nothing at run time. Lives on ChaseSystems.
/// </summary>
public class ChaseEffects : MonoBehaviour
{
    public static ChaseEffects Instance { get; private set; }

    [Tooltip("Additive VFX particle material (VFX_Particle).")]
    [SerializeField] private Material particleMaterial;
    [SerializeField, Range(0f, 10f)] private float particleGlow = 3f;
    [SerializeField, Range(0f, 3f)] private float sparkGravity = 0.8f;
    [SerializeField, Range(2, 16)] private int soundSources = 8;

    private ParticleSystem sparks, flashes;
    private AudioSource[] sources;
    private int nextSource;
    private Transform root;

    private void Awake()
    {
        Instance = this;
        root = new GameObject("ChaseEffects").transform; // scene root: moved by the floating-origin shift like everything else
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject, gameObject.scene);
        var block = new MaterialPropertyBlock();
        if (particleMaterial != null)
        {
            sparks = PlayerAttackEffects.CreateImpactParticles("Chase_Sparks", root, particleMaterial, true, 256, particleGlow, sparkGravity, block);
            flashes = PlayerAttackEffects.CreateImpactParticles("Chase_Flash", root, particleMaterial, false, 96, particleGlow, 0f, block);
        }
        sources = new AudioSource[soundSources];
        for (int i = 0; i < soundSources; i++)
        {
            var go = new GameObject("ChaseSound " + i);
            go.transform.SetParent(root, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0.6f;
            s.minDistance = 6f;
            s.maxDistance = 70f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.dopplerLevel = 0f;
            sources[i] = s;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>An impact burst (sparks, ring, flash) at <paramref name="point"/>, aimed along <paramref name="direction"/>.</summary>
    public void Burst(ImpactSettings settings, Vector3 point, Vector3 direction)
    {
        if (settings == null || sparks == null) return;
        PlayerAttackEffects.EmitImpact(sparks, flashes, settings, point, direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.up);
    }

    /// <summary>Plays one of <paramref name="clips"/> at <paramref name="point"/> (no-op without clips).</summary>
    public void Sound(AudioClip[] clips, Vector3 point, float volume = 1f, float pitchMin = 0.92f, float pitchMax = 1.08f)
    {
        if (clips == null || clips.Length == 0 || sources == null) return;
        var clip = clips[Random.Range(0, clips.Length)];
        if (clip == null) return;
        var s = sources[nextSource];
        nextSource = (nextSource + 1) % sources.Length;
        s.transform.position = point;
        s.pitch = Random.Range(pitchMin, pitchMax);
        s.PlayOneShot(clip, volume);
    }
}
