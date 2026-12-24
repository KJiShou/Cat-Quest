using UnityEngine;
using UnityEngine.UI;

// A single translucent quad at each edge leaves the middle of the stage unobscured.
[RequireComponent(typeof(CanvasRenderer))]
public sealed class MobileBossShade : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        Pair(0, new Color32(8, 24, 46, 250));
        Pair(.31f, new Color32(8, 24, 46, 0));
        Pair(.66f, new Color32(8, 24, 46, 0));
        Pair(1, new Color32(8, 24, 46, 173));
        void Pair(float height, Color32 tint)
        {
            float y = r.yMin + height * r.height;
            int i = vh.currentVertCount;
            vh.AddVert(new Vector3(r.xMin, y), tint, Vector2.zero);
            vh.AddVert(new Vector3(r.xMax, y), tint, Vector2.zero);
            if (i == 0) return;
            vh.AddTriangle(i - 2, i, i + 1);
            vh.AddTriangle(i - 2, i + 1, i - 1);
        }
    }
}
