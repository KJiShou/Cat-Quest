using UnityEngine;
using UnityEngine.UI;

// Reflows the existing form groups while preserving each control and draft.
public sealed class MobileFormColumn : MonoBehaviour, ILayoutElement, ILayoutGroup
{
    private HorizontalLayoutGroup horizontal;
    private RectTransform row;
    private DrivenRectTransformTracker tracker;
    private float height;
    private float spacing;

    public static MobileFormColumn Attach(Transform row)
    {
        if (!row || !row.TryGetComponent<HorizontalLayoutGroup>(out var horizontal)) return null;
        var column = row.gameObject.AddComponent<MobileFormColumn>();
        column.horizontal = horizontal;
        column.row = (RectTransform)row;
        column.enabled = false;
        return column;
    }

    public void UseColumn(bool column, float gap)
    {
        if (enabled == column && Mathf.Approximately(spacing, gap)) return;
        spacing = gap;
        horizontal.enabled = !column;
        enabled = column;
        LayoutRebuilder.MarkLayoutForRebuild(row);
    }

    private void OnDisable() => tracker.Clear();

    public float minWidth => -1;
    public float preferredWidth => -1;
    public float flexibleWidth => -1;
    public float minHeight => height;
    public float preferredHeight => height;
    public float flexibleHeight => 0;
    public int layoutPriority => 2;

    public void CalculateLayoutInputHorizontal() { }

    public void CalculateLayoutInputVertical()
    {
        height = horizontal.padding.vertical;
        foreach (RectTransform child in row)
            if (Participates(child)) height += FieldHeight(child) + spacing;
        height = Mathf.Max(horizontal.padding.vertical, height - spacing);
    }

    public void SetLayoutHorizontal()
    {
        tracker.Clear();
        foreach (RectTransform child in row)
        {
            if (!Participates(child)) continue;
            tracker.Add(this, child, DrivenTransformProperties.Anchors
                | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            child.anchorMin = Vector2.up;
            child.anchorMax = Vector2.one;
            var size = child.sizeDelta;
            size.x = -horizontal.padding.horizontal;
            child.sizeDelta = size;
            var position = child.anchoredPosition;
            position.x = horizontal.padding.left - horizontal.padding.horizontal * child.pivot.x;
            child.anchoredPosition = position;
        }
    }

    public void SetLayoutVertical()
    {
        float top = horizontal.padding.top;
        foreach (RectTransform child in row)
        {
            if (!Participates(child)) continue;
            float fieldHeight = FieldHeight(child);
            child.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, fieldHeight);
            var position = child.anchoredPosition;
            position.y = -top - fieldHeight * (1 - child.pivot.y);
            child.anchoredPosition = position;
            top += fieldHeight + spacing;
        }
    }

    private static float FieldHeight(RectTransform child) => Mathf.Max(48, LayoutUtility.GetPreferredHeight(child));

    private static bool Participates(RectTransform child) =>
        child.gameObject.activeSelf && (!child.TryGetComponent<LayoutElement>(out var item) || !item.ignoreLayout);
}
