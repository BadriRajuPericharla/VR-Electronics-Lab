using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Simple filled warning triangle drawn as a UI mesh graphic. The colour is the
/// Graphic colour, so the guided warning panel can tint it by risk level.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class TriangleGraphic : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();

        Rect r = rectTransform.rect;
        const float inset = 2f;
        Vector2 top = new Vector2(r.center.x, r.yMax - inset);
        Vector2 left = new Vector2(r.xMin + inset, r.yMin + inset);
        Vector2 right = new Vector2(r.xMax - inset, r.yMin + inset);

        Color32 c = color;
        vh.AddVert(left, c, new Vector2(0f, 0f));
        vh.AddVert(top, c, new Vector2(0.5f, 1f));
        vh.AddVert(right, c, new Vector2(1f, 0f));
        vh.AddTriangle(0, 1, 2);
    }
}
