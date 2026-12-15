using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Motorcycle chase HUD, built at runtime under the HUD canvas it sits on (no prefab wiring):
///   • distance ridden (top centre) with the best distance under it;
///   • a DANGER meter: how close the pursuing giant is (fills red, pulses near the end);
///   • the tutorial / hint prompt, in the same look as the levels' tutorial prompts (dark box, cyan accent), placed in
///     the upper part of the screen so it never covers the road;
///   • a red flash when the bike is hit;
///   • the bike blaster's heat bar (cyan, turning orange; OVERHEATED pulses while it is locked) and the number of
///     enemies downed, top right under the health bar (2026-12-15);
///   • a checkpoint banner under the prompt box ("CHECKPOINT  ·  1100 M"), its own element so it never replaces a hint.
/// </summary>
public class ChaseHUD : MonoBehaviour
{
    [SerializeField] private TMP_FontAsset font;
    [SerializeField] private Color accent = new Color(0.35f, 0.85f, 1f, 0.95f);
    [SerializeField] private Color danger = new Color(1f, 0.22f, 0.15f, 1f);

    private RectTransform root;
    private TextMeshProUGUI distanceText, bestText, promptText;
    private RectTransform dangerFill;
    private Image dangerFillImage;
    private CanvasGroup promptGroup, dangerGroup, flash;
    private float promptTarget, promptHideAt = -1f;
    private float flashAlpha;
    private int shownMetres = -1, shownBest = -1, shownKills = -1;
    private bool shownOverheated;
    private const float DangerWidth = 360f;
    private const float HeatWidth = 260f;
    private RectTransform heatFill;
    private Image heatFillImage;
    private TextMeshProUGUI heatLabel, killsText;
    private CanvasGroup blasterGroup;
    private TextMeshProUGUI checkpointText;
    private CanvasGroup checkpointGroup;
    private float checkpointTarget, checkpointHideAt = -1f;
    private readonly Color checkpointColor = new Color(0.55f, 1f, 0.65f, 1f);
    private readonly Color heatCool = new Color(0.35f, 0.85f, 1f, 1f), heatHot = new Color(1f, 0.45f, 0.12f, 1f);

    private void Awake() => Build();

    private void Build()
    {
        root = (RectTransform)new GameObject("ChaseHUD", typeof(RectTransform)).transform;
        root.gameObject.layer = gameObject.layer;
        root.SetParent(transform, false);
        Stretch(root);

        // Hit flash (under everything else).
        var flashImg = Img("HitFlash", root, new Color(1f, 0.1f, 0.06f, 0.35f));
        Stretch(flashImg.rectTransform);
        flash = flashImg.gameObject.AddComponent<CanvasGroup>();
        flash.alpha = 0f;
        flash.blocksRaycasts = flash.interactable = false;

        distanceText = Text("Distance", root, "0 M", 54f, FontStyles.Bold, Color.white);
        Place(distanceText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(500f, 64f));
        distanceText.characterSpacing = 6f;
        bestText = Text("Best", root, "", 22f, FontStyles.Normal, new Color(0.7f, 0.82f, 0.92f));
        Place(bestText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(500f, 30f));
        bestText.characterSpacing = 4f;

        var meter = new GameObject("Danger", typeof(RectTransform)).GetComponent<RectTransform>();
        meter.SetParent(root, false);
        Place(meter, new Vector2(0.5f, 1f), new Vector2(0f, -128f), new Vector2(DangerWidth + 8f, 34f));
        dangerGroup = meter.gameObject.AddComponent<CanvasGroup>();
        dangerGroup.blocksRaycasts = dangerGroup.interactable = false;
        var label = Text("Label", meter, "DANGER", 18f, FontStyles.Bold, danger);
        Place(label.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(DangerWidth, 20f));
        label.characterSpacing = 8f;
        var back = Img("Back", meter, new Color(0.02f, 0.05f, 0.09f, 0.7f));
        Place(back.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(DangerWidth + 8f, 14f));
        dangerFillImage = Img("Fill", back.rectTransform, danger);
        dangerFill = dangerFillImage.rectTransform;
        dangerFill.anchorMin = new Vector2(0f, 0f);
        dangerFill.anchorMax = new Vector2(0f, 1f);
        dangerFill.pivot = new Vector2(0f, 0.5f);
        dangerFill.offsetMin = new Vector2(4f, 3f);
        dangerFill.offsetMax = new Vector2(4f, -3f);

        // Blaster: heat bar and downed count, top right.
        var blaster = new GameObject("Blaster", typeof(RectTransform)).GetComponent<RectTransform>();
        blaster.SetParent(root, false);
        blaster.anchorMin = blaster.anchorMax = blaster.pivot = new Vector2(1f, 1f);
        blaster.anchoredPosition = new Vector2(-40f, -100f); // under the health bar (top right, 380 x 38 at -40)
        blaster.sizeDelta = new Vector2(HeatWidth + 8f, 78f);
        blasterGroup = blaster.gameObject.AddComponent<CanvasGroup>();
        blasterGroup.blocksRaycasts = blasterGroup.interactable = false;
        blasterGroup.alpha = 0f;
        heatLabel = Text("Label", blaster, "BLASTER", 18f, FontStyles.Bold, heatCool);
        Place(heatLabel.rectTransform, new Vector2(0.5f, 1f), Vector2.zero, new Vector2(HeatWidth, 22f));
        heatLabel.alignment = TextAlignmentOptions.Right;
        heatLabel.characterSpacing = 8f;
        var heatBack = Img("Back", blaster, new Color(0.02f, 0.05f, 0.09f, 0.7f));
        Place(heatBack.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(HeatWidth + 8f, 14f));
        heatFillImage = Img("Fill", heatBack.rectTransform, heatCool);
        heatFill = heatFillImage.rectTransform;
        heatFill.anchorMin = new Vector2(0f, 0f);
        heatFill.anchorMax = new Vector2(0f, 1f);
        heatFill.pivot = new Vector2(0f, 0.5f);
        heatFill.offsetMin = new Vector2(4f, 3f);
        heatFill.offsetMax = new Vector2(4f, -3f);
        killsText = Text("Downed", blaster, "", 22f, FontStyles.Bold, new Color(0.92f, 0.96f, 1f));
        Place(killsText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -46f), new Vector2(HeatWidth, 30f));
        killsText.alignment = TextAlignmentOptions.Right;
        killsText.characterSpacing = 4f;

        // Prompt (tutorial / hints): upper third, clear of the road.
        var prompt = new GameObject("Prompt", typeof(RectTransform)).GetComponent<RectTransform>();
        prompt.SetParent(root, false);
        Place(prompt, new Vector2(0.5f, 1f), new Vector2(0f, -196f), new Vector2(900f, 84f));
        promptGroup = prompt.gameObject.AddComponent<CanvasGroup>();
        promptGroup.alpha = 0f;
        promptGroup.blocksRaycasts = promptGroup.interactable = false;
        var pb = Img("Backing", prompt, new Color(0.02f, 0.05f, 0.09f, 0.62f));
        Stretch(pb.rectTransform);
        var pa = Img("Accent", prompt, accent);
        pa.rectTransform.anchorMin = new Vector2(0f, 0f);
        pa.rectTransform.anchorMax = new Vector2(0f, 1f);
        pa.rectTransform.pivot = new Vector2(0f, 0.5f);
        pa.rectTransform.sizeDelta = new Vector2(5f, 0f);
        promptText = Text("Label", prompt, "", 30f, FontStyles.Normal, new Color(0.92f, 0.96f, 1f));
        Stretch(promptText.rectTransform);
        promptText.rectTransform.offsetMin = new Vector2(26f, 6f);
        promptText.rectTransform.offsetMax = new Vector2(-20f, -6f);
        promptText.enableAutoSizing = true;
        promptText.fontSizeMin = 20f;
        promptText.fontSizeMax = 30f;

        // Checkpoint banner: under the prompt box, green like a lit checkpoint gate.
        var cp = new GameObject("Checkpoint", typeof(RectTransform)).GetComponent<RectTransform>();
        cp.SetParent(root, false);
        Place(cp, new Vector2(0.5f, 1f), new Vector2(0f, -296f), new Vector2(640f, 56f));
        checkpointGroup = cp.gameObject.AddComponent<CanvasGroup>();
        checkpointGroup.alpha = 0f;
        checkpointGroup.blocksRaycasts = checkpointGroup.interactable = false;
        var cb = Img("Backing", cp, new Color(0.02f, 0.05f, 0.09f, 0.62f));
        Stretch(cb.rectTransform);
        foreach (float y in new[] { 0f, 1f })
        {
            var line = Img(y > 0f ? "LineTop" : "LineBottom", cp, checkpointColor);
            line.rectTransform.anchorMin = new Vector2(0f, y);
            line.rectTransform.anchorMax = new Vector2(1f, y);
            line.rectTransform.pivot = new Vector2(0.5f, y);
            line.rectTransform.sizeDelta = new Vector2(0f, 3f);
        }
        checkpointText = Text("Label", cp, "", 28f, FontStyles.Bold, checkpointColor);
        Stretch(checkpointText.rectTransform);
        checkpointText.characterSpacing = 8f;
        checkpointText.enableAutoSizing = true;
        checkpointText.fontSizeMin = 18f;
        checkpointText.fontSizeMax = 28f;
    }

    /// <summary>Shows the checkpoint banner for <paramref name="seconds"/>.</summary>
    public void ShowCheckpoint(string text, float seconds = 2.6f)
    {
        checkpointText.text = text;
        checkpointTarget = 1f;
        checkpointHideAt = Time.time + seconds;
    }

    /// <summary>Hides the checkpoint banner now (the run ended: its timer would freeze under the Game Over screen).</summary>
    public void HideCheckpoint() { checkpointTarget = 0f; checkpointHideAt = -1f; }

    /// <summary>Shows a prompt; it stays for <paramref name="seconds"/> (0 = until <see cref="HidePrompt"/>).</summary>
    public void ShowPrompt(string text, float seconds = 0f)
    {
        promptText.text = text;
        promptTarget = 1f;
        promptHideAt = seconds > 0f ? Time.time + seconds : -1f;
    }

    public void HidePrompt() { promptTarget = 0f; promptHideAt = -1f; }
    public bool PromptVisible => promptTarget > 0f;

    public void Flash() => flashAlpha = 1f;

    public void SetDistance(float metres, float best)
    {
        int m = Mathf.FloorToInt(Mathf.Max(0f, metres));
        if (m != shownMetres) { shownMetres = m; distanceText.text = $"{m} M"; }
        int b = Mathf.FloorToInt(Mathf.Max(0f, best));
        if (b != shownBest) { shownBest = b; bestText.text = b > 0 ? $"BEST {b} M" : ""; }
    }

    public void SetDanger(float proximity, bool visible)
    {
        dangerGroup.alpha = Mathf.MoveTowards(dangerGroup.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        float p = Mathf.Clamp01(proximity);
        dangerFill.sizeDelta = new Vector2(DangerWidth * p, dangerFill.sizeDelta.y);
        float pulse = p > 0.65f ? 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 10f)) : 1f;
        dangerFillImage.color = new Color(danger.r, danger.g, danger.b, pulse);
    }

    /// <summary>Blaster readout: heat 0..1, locked while overheated, enemies downed. Hidden until first shown.</summary>
    public void SetBlaster(float heat01, bool overheated, int kills, bool visible = true)
    {
        blasterGroup.alpha = Mathf.MoveTowards(blasterGroup.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * 4f);
        float h = Mathf.Clamp01(heat01);
        heatFill.sizeDelta = new Vector2(HeatWidth * h, heatFill.sizeDelta.y);
        Color c = Color.Lerp(heatCool, heatHot, Mathf.SmoothStep(0f, 1f, h));
        if (overheated) c.a = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 9f));
        heatFillImage.color = c;
        if (overheated != shownOverheated)
        {
            shownOverheated = overheated;
            heatLabel.text = overheated ? "OVERHEATED" : "BLASTER";
            heatLabel.color = overheated ? heatHot : heatCool;
        }
        if (kills != shownKills) { shownKills = kills; killsText.text = kills > 0 ? $"DOWNED {kills}" : ""; }
    }

    private void Update()
    {
        if (promptHideAt > 0f && Time.time >= promptHideAt) HidePrompt();
        promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, promptTarget, Time.unscaledDeltaTime * 4f);
        if (checkpointHideAt > 0f && Time.time >= checkpointHideAt) { checkpointTarget = 0f; checkpointHideAt = -1f; }
        checkpointGroup.alpha = Mathf.MoveTowards(checkpointGroup.alpha, checkpointTarget, Time.unscaledDeltaTime * 5f);
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, Time.unscaledDeltaTime * 2.5f);
        flash.alpha = flashAlpha * flashAlpha;
    }

    // ---------------------------------------------------------------- helpers

    private TextMeshProUGUI Text(string name, Transform parent, string text, float size, FontStyles style, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }

    private Image Img(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = gameObject.layer;
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, anchor.y);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
