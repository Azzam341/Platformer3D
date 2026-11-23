using UnityEngine;

/// <summary>
/// Scrolls the water texture so the surface looks alive. Uses a MaterialPropertyBlock on the surface renderer
/// (the shared material is never modified) and runs on scaled time, so it freezes with the game.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class WaterSurface : MonoBehaviour
{
    private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");

    [Tooltip("Texture scroll speed in tiles per second (x, y).")]
    [SerializeField] private Vector2 scrollSpeed = new Vector2(0.04f, 0.02f);
    [Tooltip("Texture tiling across the surface (x, y). Set by the level builder from the surface size.")]
    [SerializeField] private Vector2 tiling = new Vector2(1f, 1f);

    private Renderer rend;
    private MaterialPropertyBlock block;
    private Vector2 offset;

    private void Awake()
    {
        rend = GetComponent<Renderer>();
        block = new MaterialPropertyBlock(); // never in a field initializer
        Apply();
    }

    private void Update()
    {
        offset += scrollSpeed * Time.deltaTime;
        offset.x = Mathf.Repeat(offset.x, 1f);
        offset.y = Mathf.Repeat(offset.y, 1f);
        Apply();
    }

    private void Apply()
    {
        if (rend == null || block == null) return;
        block.Clear();
        block.SetVector(BaseMapSt, new Vector4(tiling.x, tiling.y, offset.x, offset.y));
        rend.SetPropertyBlock(block);
    }
}
