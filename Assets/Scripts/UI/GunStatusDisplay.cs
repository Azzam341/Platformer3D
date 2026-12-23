using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Blaster readout under the crosshair (Gun mode only): a thin heat bar that runs cyan → orange → red and blinks while
/// the blaster is overheated, and the energy-cell count ("CELLS 24"), which pulses when cells are picked up and reads
/// "NO CELLS" when empty. Builds its own small uGUI under the canvas it sits on, so it needs no prefab or scene wiring
/// beyond being added to the HUD canvas (ForestEscapeBuilder does this).
/// </summary>
public class GunStatusDisplay : MonoBehaviour
{
    [Header("References (found automatically if empty)")]
    [SerializeField] private PlayerGun gun;
    [SerializeField] private PlayerWeaponMode weaponMode;
    [SerializeField] private PlayerInputHandler input;
    [Tooltip("Font for the cell count. Empty = TextMesh Pro's default font.")]
    [SerializeField] private TMP_FontAsset font;

    [Header("Layout (pixels at the canvas reference resolution)")]
    [Tooltip("Offset from the screen centre (the crosshair).")]
    [SerializeField] private Vector2 offset = new Vector2(0f, -58f);
    [SerializeField] private Vector2 barSize = new Vector2(150f, 7f);
    [SerializeField, Range(10f, 48f)] private float fontSize = 22f;

    [Header("Colours")]
    [SerializeField] private Color coolColor = new Color(0.4f, 0.9f, 1f, 0.95f);
    [SerializeField] private Color warmColor = new Color(1f, 0.72f, 0.25f, 0.95f);
    [SerializeField] private Color hotColor = new Color(1f, 0.25f, 0.15f, 1f);
    [SerializeField] private Color textColor = new Color(0.9f, 0.96f, 1f, 0.95f);
    [SerializeField] private Color lowColor = new Color(1f, 0.55f, 0.3f, 1f);
    [Tooltip("At or below this many cells the count turns orange.")]
    [SerializeField, Range(0, 30)] private int lowAmmo = 5;
    [SerializeField, Range(1f, 30f)] private float fadeSpeed = 10f;

    private CanvasGroup group;
    private RectTransform root, fill;
    private Image fillImage;
    private TextMeshProUGUI label;
    private int shownAmmo = int.MinValue;
    private bool shownOverheated;
    private float pulse;

    private void Awake()
    {
        if (gun == null) gun = FindAnyObjectByType<PlayerGun>();
        if (weaponMode == null) weaponMode = FindAnyObjectByType<PlayerWeaponMode>();
        if (input == null) input = FindAnyObjectByType<PlayerInputHandler>();
        Build();
    }

    private void OnEnable()
    {
        if (gun != null) gun.AmmoChanged += OnAmmoChanged;
    }

    private void OnDisable()
    {
        if (gun != null) gun.AmmoChanged -= OnAmmoChanged;
    }

    private void OnAmmoChanged(int value)
    {
        if (value > shownAmmo && shownAmmo != int.MinValue) pulse = 1f; // picked up cells
    }

    private void Build()
    {
        var go = new GameObject("GunStatus", typeof(RectTransform));
        go.layer = gameObject.layer;
        root = (RectTransform)go.transform;
        root.SetParent(transform, false);
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 1f);
        root.anchoredPosition = offset;
        root.sizeDelta = new Vector2(Mathf.Max(barSize.x, 200f), barSize.y + fontSize + 10f);
        group = go.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = group.blocksRaycasts = false;

        var back = NewImage("HeatBack", root, new Color(0.02f, 0.05f, 0.09f, 0.6f));
        back.rectTransform.anchorMin = back.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        back.rectTransform.pivot = new Vector2(0.5f, 1f);
        back.rectTransform.sizeDelta = barSize + new Vector2(4f, 4f);
        back.rectTransform.anchoredPosition = Vector2.zero;

        fillImage = NewImage("HeatFill", back.rectTransform, coolColor);
        fill = fillImage.rectTransform;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(0f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = new Vector2(2f, 2f);
        fill.offsetMax = new Vector2(2f, -2f);

        var textGo = new GameObject("Cells", typeof(RectTransform));
        textGo.layer = gameObject.layer;
        var trt = (RectTransform)textGo.transform;
        trt.SetParent(root, false);
        trt.anchorMin = new Vector2(0f, 0f);
        trt.anchorMax = new Vector2(1f, 0f);
        trt.pivot = new Vector2(0.5f, 0f);
        trt.sizeDelta = new Vector2(0f, fontSize + 6f);
        trt.anchoredPosition = Vector2.zero;
        label = textGo.AddComponent<TextMeshProUGUI>();
        if (font != null) label.font = font;
        label.fontSize = fontSize;
        label.characterSpacing = 4f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = textColor;
        label.raycastTarget = false;
        label.fontStyle = FontStyles.Bold;
    }

    private Image NewImage(string name, RectTransform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private void Update()
    {
        if (group == null) return;
        bool show = gun != null && weaponMode != null && weaponMode.IsGunMode && (input == null || (input.InputEnabled && !input.IsPaused));
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, fadeSpeed * Time.unscaledDeltaTime);
        if (gun == null) return;

        // Heat bar.
        float heat = gun.Heat01;
        float width = (barSize.x) * heat;
        fill.sizeDelta = new Vector2(width, fill.sizeDelta.y);
        Color c = heat < 0.6f ? Color.Lerp(coolColor, warmColor, heat / 0.6f) : Color.Lerp(warmColor, hotColor, (heat - 0.6f) / 0.4f);
        if (gun.IsOverheated) c = Color.Lerp(hotColor, Color.white, Mathf.Abs(Mathf.Sin(Time.unscaledTime * 10f)) * 0.5f);
        fillImage.color = c;

        // Cell count / state text (only rebuilt when it changes).
        int ammo = gun.UsesAmmo ? gun.Ammo : -1;
        if (ammo != shownAmmo || gun.IsOverheated != shownOverheated)
        {
            shownAmmo = ammo;
            shownOverheated = gun.IsOverheated;
            if (gun.IsOverheated) label.text = "OVERHEATED";
            else if (!gun.UsesAmmo) label.text = "";
            else if (ammo <= 0) label.text = "NO CELLS";
            else label.text = $"<size=70%>CELLS</size>  {ammo}<size=70%> / {gun.MaxAmmo}</size>";
        }
        Color tc = gun.IsOverheated || (gun.UsesAmmo && ammo <= 0) ? hotColor : gun.UsesAmmo && ammo <= lowAmmo ? lowColor : textColor;
        if (gun.IsOverheated) tc.a *= 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 8f));
        label.color = tc;

        // Pickup pulse.
        pulse = Mathf.MoveTowards(pulse, 0f, Time.unscaledDeltaTime * 3f);
        root.localScale = Vector3.one * (1f + 0.25f * pulse * pulse);
    }
}
