using TMPro;
using UnityEngine;

/// <summary>
/// The game's comic look, shared by every story sequence (chapter intros, discoveries, boss introductions):
/// fonts, panel frame style, caption and alert boxes, effect textures and the skip prompt. Sequences reference one
/// theme, so restyling the theme restyles every sequence.
/// </summary>
[CreateAssetMenu(fileName = "ComicTheme", menuName = "Platformer3D/Story/Comic Theme")]
public class ComicTheme : ScriptableObject
{
    [Header("Fonts")]
    [Tooltip("Narration captions and labels.")]
    public TMP_FontAsset captionFont;
    public Material captionMaterial;
    [Tooltip("Onomatopoeia (sound-effect words).")]
    public TMP_FontAsset sfxFont;
    [Tooltip("Sound-effect words: a heavy ink outline and a drop shadow.")]
    public Material sfxMaterial;

    [Header("Panel frames")]
    [Tooltip("Outer keyline of every panel.")]
    public Color keylineColor = new Color(0.93f, 0.95f, 0.98f, 1f);
    [Min(0f)] public float keylineWidth = 7f;
    [Tooltip("Ink line inside the keyline, between the keyline and the art.")]
    public Color inkColor = new Color(0.01f, 0.01f, 0.02f, 1f);
    [Min(0f)] public float inkWidth = 4f;
    public Color shadowColor = new Color(0f, 0f, 0f, 0.6f);
    [Tooltip("Drop shadow offset in page pixels (y down).")]
    public Vector2 shadowOffset = new Vector2(16f, 18f);

    [Header("Captions")]
    public Color captionBoxColor = new Color(0.02f, 0.025f, 0.04f, 0.94f);
    public Color captionTextColor = new Color(0.96f, 0.97f, 1f, 1f);
    public Color captionAccentColor = new Color(0.33f, 0.84f, 1f, 1f);
    [Min(8f)] public float captionSize = 46f;

    [Header("Alerts and titles")]
    public Color alertBoxColor = new Color(0.78f, 0.04f, 0.07f, 0.96f);
    public Color alertTextColor = new Color(1f, 0.95f, 0.93f, 1f);
    public Color titleColor = new Color(0.96f, 0.97f, 1f, 1f);
    public Color titleAccentColor = new Color(0.33f, 0.84f, 1f, 1f);

    [Header("Page and effect textures")]
    [Tooltip("Tileable halftone dots laid over the page background.")]
    public Texture2D halftone;
    [Tooltip("Pixels of the halftone tile on the page.")]
    [Min(8f)] public float halftoneTile = 96f;
    [Tooltip("Material for additive glows (eyes, energy, muzzle flash). Empty = normal blending.")]
    public Material additiveMaterial;

    [Header("Skip prompt")]
    public Color skipTextColor = new Color(0.85f, 0.9f, 0.96f, 1f);
    public Color skipBoxColor = new Color(0.02f, 0.03f, 0.05f, 0.7f);
}
