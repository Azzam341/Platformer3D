using UnityEngine;

/// <summary>
/// Scrolls a renderer's base texture (e.g. a waterfall sheet) through a MaterialPropertyBlock, so the shared
/// material asset is never modified. Uses scaled time, so it freezes with the game when a menu opens.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class TextureScroll : MonoBehaviour
{
    [Tooltip("UV offset per second (V positive = the texture moves down the sheet).")]
    [SerializeField] private Vector2 speed = new Vector2(0f, 1f);
    [Tooltip("Texture scale/offset property of the shader (URP: _BaseMap_ST).")]
    [SerializeField] private string property = "_BaseMap_ST";

    private Renderer target;
    private MaterialPropertyBlock block;
    private Vector4 baseScaleOffset;
    private Vector2 offset;
    private int propertyId;

    private void Awake()
    {
        target = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        propertyId = Shader.PropertyToID(property);
        var m = target.sharedMaterial;
        baseScaleOffset = m != null && m.HasProperty(propertyId) ? m.GetVector(propertyId) : new Vector4(1f, 1f, 0f, 0f);
    }

    private void Update()
    {
        offset += speed * Time.deltaTime;
        offset.x = Mathf.Repeat(offset.x, 1f);
        offset.y = Mathf.Repeat(offset.y, 1f);
        target.GetPropertyBlock(block);
        block.SetVector(propertyId, new Vector4(baseScaleOffset.x, baseScaleOffset.y, baseScaleOffset.z + offset.x, baseScaleOffset.w + offset.y));
        target.SetPropertyBlock(block);
    }
}
