using UnityEngine;

/// <summary>
/// Motorcycle sound: an engine loop whose pitch and level follow the speed (with a rev on take-off and a dip on
/// landing), and one-shots for jumping, landing, hits, edge scrapes, ravine falls and the crash.
/// </summary>
public class BikeAudio : MonoBehaviour
{
    [SerializeField] private BikeController bike;
    [SerializeField] private AudioSource engine;
    [SerializeField] private AudioSource effects;
    [SerializeField] private Vector2 enginePitch = new Vector2(0.75f, 1.45f);
    [SerializeField] private Vector2 engineVolume = new Vector2(0.35f, 0.6f);
    [SerializeField, Range(5f, 50f)] private float topSpeed = 36f;
    [SerializeField] private SoundCue jump = new SoundCue();
    [SerializeField] private SoundCue land = new SoundCue();
    [SerializeField] private SoundCue hit = new SoundCue();
    [SerializeField] private SoundCue scrape = new SoundCue { cooldown = 0.4f };
    [SerializeField] private SoundCue fall = new SoundCue();
    [SerializeField] private SoundCue crash = new SoundCue();

    [Tooltip("Rush when a boost starts.")]
    [SerializeField] private SoundCue boost = new SoundCue();

    private float rev, boostTone;

    private void Awake()
    {
        if (bike == null) bike = GetComponentInParent<BikeController>();
    }

    private void OnEnable()
    {
        if (bike == null) return;
        bike.Jump.Jumped += OnJumped;
        bike.Jump.Landed += OnLanded;
        bike.HitHazard += OnHit;
        bike.EdgeScrape += OnScrape;
        bike.FellIntoGap += OnFall;
        bike.Crashed += OnCrash;
        bike.BoostStarted += OnBoost;
    }

    private void OnDisable()
    {
        if (bike == null) return;
        bike.Jump.Jumped -= OnJumped;
        bike.Jump.Landed -= OnLanded;
        bike.HitHazard -= OnHit;
        bike.EdgeScrape -= OnScrape;
        bike.FellIntoGap -= OnFall;
        bike.Crashed -= OnCrash;
        bike.BoostStarted -= OnBoost;
    }

    private void OnJumped() { rev = 1f; jump.Play(effects); }
    private void OnLanded(float impact) { rev = -0.6f; land.Play(effects, Mathf.Clamp01(0.4f + impact / 14f)); }
    private void OnHit(ChaseHazard h) { rev = -1f; hit.Play(effects); }
    private void OnScrape() => scrape.Play(effects);
    private void OnFall() => fall.Play(effects);
    private void OnCrash() => crash.Play(effects);
    private void OnBoost() { rev = 0.8f; boost.Play(effects); }

    private void Update()
    {
        if (engine == null || bike == null) return;
        bool running = bike.CurrentMode != BikeController.Mode.Parked;
        if (!running) { if (engine.isPlaying) engine.Stop(); return; } // silent under the story comic
        rev = Mathf.MoveTowards(rev, 0f, Time.deltaTime * 2.5f);
        float k = Mathf.Clamp01(bike.Speed / topSpeed);
        boostTone = Mathf.MoveTowards(boostTone, bike.Boosting ? 0.3f : -0.1f * bike.BrakeAmount, Time.deltaTime * 1.2f);
        engine.pitch = Mathf.Lerp(enginePitch.x, enginePitch.y, k) + rev * 0.18f + (bike.Jump.Airborne ? 0.12f : 0f) + boostTone;
        float vol = Mathf.Lerp(engineVolume.x, engineVolume.y, k);
        if (bike.CurrentMode == BikeController.Mode.Crashed || bike.CurrentMode == BikeController.Mode.Seized) vol = Mathf.MoveTowards(engine.volume, 0f, Time.deltaTime * 0.6f);
        // The ending: the engine dies away as the slide stops (the results screen follows).
        else if (bike.CurrentMode == BikeController.Mode.Cinematic) vol *= Mathf.Clamp01(bike.Speed / 8f);
        engine.volume = vol;
        if (!engine.isPlaying && engine.clip != null) engine.Play();
    }
}
