using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Simple filled circle drawn as a UI mesh graphic. Used for the bright yellow
/// terminal dots on the guided whiteboard schematic.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class CircleGraphic : MaskableGraphic
{
    [SerializeField] private int segments = 32;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect r = rectTransform.rect;
        Vector2 center = r.center;
        float radius = Mathf.Min(r.width, r.height) * 0.5f;
        if (radius <= 0f) return;

        int count = Mathf.Clamp(segments, 8, 64);
        Color32 tint = color;

        vh.AddVert(center, tint, new Vector2(0.5f, 0.5f));
        for (int i = 0; i <= count; i++)
        {
            float angle = Mathf.PI * 2f * i / count;
            float cos = Mathf.Cos(angle);
            float sin = Mathf.Sin(angle);
            Vector2 p = center + new Vector2(cos, sin) * radius;
            vh.AddVert(p, tint, new Vector2(cos * 0.5f + 0.5f, sin * 0.5f + 0.5f));
        }

        for (int i = 0; i < count; i++)
            vh.AddTriangle(0, i + 1, i + 2);
    }
}
