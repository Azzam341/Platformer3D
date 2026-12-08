using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// HUD for the combat mode: a small label showing PUNCH or BLASTER with the switch control for the device in use,
/// and the crosshair at the centre of the screen, shown only in Gun mode. The crosshair turns red while the aim ray
/// is on something that can take damage.
/// </summary>
public class CombatModeDisplay : MonoBehaviour
{
    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerWeaponMode weaponMode;
    [SerializeField] private PlayerGun gun;
    [SerializeField] private PlayerInputHandler input;

    [Header("Mode label")]
    [SerializeField] private TMP_Text modeText;
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private Image accent;
    [SerializeField] private Color punchColor = new Color(1f, 0.72f, 0.35f);
    [SerializeField] private Color gunColor = new Color(0.4f, 0.85f, 1f);

    [Header("Crosshair")]
    [SerializeField] private CanvasGroup crosshair;
    [SerializeField] private Graphic[] crosshairParts = System.Array.Empty<Graphic>();
    [SerializeField] private Color crosshairColor = new Color(0.75f, 0.95f, 1f, 0.9f);
    [SerializeField] private Color crosshairOnTargetColor = new Color(1f, 0.4f, 0.35f, 0.95f);
    [SerializeField, Range(1f, 30f)] private float crosshairFadeSpeed = 10f;

    private void Awake()
    {
        if (weaponMode == null) weaponMode = FindAnyObjectByType<PlayerWeaponMode>();
        if (gun == null) gun = FindAnyObjectByType<PlayerGun>();
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        if (crosshair != null) crosshair.alpha = 0f;
    }

    private void OnEnable()
    {
        if (weaponMode != null) weaponMode.ModeChanged += OnModeChanged;
        if (input != null) input.SchemeChanged += OnSchemeChanged;
    }

    private void OnDisable()
    {
        if (weaponMode != null) weaponMode.ModeChanged -= OnModeChanged;
        if (input != null) input.SchemeChanged -= OnSchemeChanged;
    }

    private void Start() => Refresh();

    private void OnModeChanged(PlayerWeaponMode.CombatMode mode) => Refresh();
    private void OnSchemeChanged(PlayerInputHandler.InputScheme scheme) => Refresh();

    private void Refresh()
    {
        bool gunMode = weaponMode != null && weaponMode.IsGunMode;
        if (modeText != null)
        {
            modeText.text = gunMode ? "BLASTER" : "PUNCH";
            modeText.color = gunMode ? gunColor : punchColor;
        }
        if (accent != null) accent.color = gunMode ? gunColor : punchColor;
        if (hintText != null)
        {
            var scheme = input != null ? input.ActiveScheme : PlayerInputHandler.InputScheme.KeyboardMouse;
            string key = scheme == PlayerInputHandler.InputScheme.Gamepad ? "Y"
                       : scheme == PlayerInputHandler.InputScheme.Touch ? "MODE" : "RMB";
            hintText.text = $"{key}  switch";
        }
    }

    private void Update()
    {
        if (crosshair == null) return;
        bool show = weaponMode != null && weaponMode.IsGunMode && (input == null || (input.InputEnabled && !input.IsPaused));
        crosshair.alpha = Mathf.MoveTowards(crosshair.alpha, show ? 1f : 0f, crosshairFadeSpeed * Time.unscaledDeltaTime);
        if (crosshair.alpha <= 0f) return;
        var c = gun != null && gun.AimOnTarget ? crosshairOnTargetColor : crosshairColor;
        foreach (var g in crosshairParts) if (g != null) g.color = c;
    }
}
