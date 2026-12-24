using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Relayout of the existing Insights card. The statistics presenter still
// owns filtering, navigation, the graph data and the recycled tag buttons.
internal sealed class FocusStatisticsPhoneLayout
{
    readonly FocusStatisticsUI view;
    readonly RectTransform panel, card, chart;
    Vector2 lastSize;
    Rect lastSafe;
    float unit;
    int tagCount = -1;

    public FocusStatisticsPhoneLayout(FocusStatisticsUI owner)
    {
        view = owner;
        panel = (RectTransform)view.panel.transform;
        card = (RectTransform)panel.Find("Card");
        chart = (RectTransform)view.graph.transform.parent;
        panel.GetComponent<Image>().color = new Color32(220, 240, 255, 255);
    }

    public void Fit()
    {
        float u = MobileDesignTokens.Units(panel);
        if (u <= 0) return;
        var size = panel.rect.size;
        var safe = Screen.safeArea;
        int count = view.Data?.tags.Count ?? 0;
        if (lastSize == size && lastSafe == safe && Mathf.Approximately(unit, u) && tagCount == count) return;
        lastSize = size;
        lastSafe = safe;
        tagCount = count;
        unit = u;

        // The standalone page is already inside the safe area. Its copy in
        // the setup sheet is mounted directly under the full-screen canvas.
        bool fullScreen = !panel.IsChildOf(view.transform);
        float density = MobileMainNavigation.DisplayDensity;
        if (!fullScreen)
        {
            // Cover the hidden dock without resizing the scrolling Focus page.
            // Closing restores the exact controls that opened the chart.
            float extend = Mathf.Max(0, safe.height / density * u - ((RectTransform)panel.parent).rect.height);
            if (!Mathf.Approximately(-panel.offsetMin.y, extend))
                panel.offsetMin = new Vector2(panel.offsetMin.x, -extend);
            size = panel.rect.size;
        }
        float width = (fullScreen ? safe.width / density : size.x / u) - 20;
        float height = (fullScreen ? safe.height / density : size.y / u) - 18;
        if (width < 240 || height < 240) return;
        float x = fullScreen ? safe.xMin / density : 0;
        float y = fullScreen ? (Screen.height - safe.yMax) / density : 0;
        Place(card, x + 10, y + 9, width, height);
        MobileTheme.Surface(card.GetComponent<Image>(), 25 * u, Color.white);
        bool wide = width >= 500 && height < width;
        float split = wide ? width * .565f : width - 12;
        float graphWidth = split - 12;
        float rangeTop = wide ? 58 : 110;
        float tabLeft = wide ? width - 354 : 12;
        float span = (wide ? 245 : width - 24) / view.periods.Length;
        Place(card.Find("InsightsIcon"), 16, 18, 22, 22);
        Text(card.Find("Title"), 43, 5, wide ? tabLeft - 49 : width - 152, 48, 20);
        Circle(view.today, width - 100, 8);
        Circle(view.close, width - 52, 8);
        for (int i = 0; i < view.periods.Length; ++i)
        {
            var tab = view.periods[i];
            Place(tab.transform, tabLeft + span * i + 2, wide ? 8 : 59, span - 4, 42);
            MobileTheme.Pill(tab.image, 42 * u, tab.image.color);
            var label = tab.GetComponentInChildren<TMP_Text>(true);
            TaskUIBuilder.Stretch(label.rectTransform, 2 * u, 2 * u);
            MobilePopupLayout.FitText(label, 15 * u, 12 * u);
            MobileDesignTokens.MinimumHitArea(tab.image, 46 * u, 2 * u);
        }
        Circle(view.previous, 12, rangeTop);
        Circle(view.next, split - 42, rangeTop);
        Text(view.range.transform, 56, rangeTop, graphWidth - 88, 42, 16, TextAlignmentOptions.Center);
        float right = wide ? width * .565f + 12 : 12;
        float space = width - right - 12;
        float summaryTop = wide ? 58 : 156;
        Metric("FocusTimeIcon", "TotalTitle", view.total, right + 3, space * .57f);
        Metric("SessionIcon", "SessionLabel", view.sessionCount, right + space * .59f, space * .41f);
        float graphTop = wide ? 107 : 217;
        float graphHeight = wide || count == 0 ? height - graphTop - 14
            : Mathf.Clamp((height - graphTop) * .54f, 158, 318);
        Place(chart, 12, graphTop, graphWidth, graphHeight);
        MobileTheme.Surface(chart.GetComponent<Image>(), 19 * u, new Color32(243, 248, 255, 255));
        Text(view.chartTitle.transform, 14, 2, graphWidth - 28, 30, 16);
        Text(view.detail.transform, 8, graphHeight - 29, graphWidth - 16, 28, 13, TextAlignmentOptions.Center);
        Text(view.empty.transform, 16, 40, graphWidth - 32, graphHeight - 92, 16, TextAlignmentOptions.Center);
        TaskUIBuilder.Stretch(view.graph.rectTransform, 43 * u, 16 * u, 39 * u, 54 * u);
        foreach (var label in view.yLabels)
        {
            var rect = label.rectTransform;
            rect.pivot = new Vector2(1, .5f);
            rect.anchoredPosition = Vector2.left * (3 * u);
            rect.sizeDelta = new Vector2(38, 17) * u;
            label.alignment = TextAlignmentOptions.MidlineRight;
            MobilePopupLayout.FitText(label, 11 * u, 9 * u);
        }
        FitBuckets();
        var scroll = view.tagContent.parent.parent;
        var heading = card.Find("TagsHeading");
        var icon = card.Find("TagsIcon");
        scroll.gameObject.SetActive(count > 0);
        heading.gameObject.SetActive(count > 0);
        icon.gameObject.SetActive(count > 0);
        view.allTags.gameObject.SetActive(count > 0);
        if (count == 0) return;
        float tagTop = wide ? 119 : graphTop + graphHeight + 5;
        Place(icon, right + 4, tagTop + 11, 20, 20);
        Text(heading, right + 31, tagTop, space - 84, 42, 16);
        Circle(view.allTags, width - 54, tagTop);
        Place(scroll, right, tagTop + 47, space, height - tagTop - 59);
        view.tagContent.GetComponent<VerticalLayoutGroup>().spacing = 7 * u;
        if (!view.tagTemplate.transform.IsChildOf(view.tagContent)) FitRow(view.tagTemplate);
        foreach (var row in view.tagContent.GetComponentsInChildren<Button>(true)) FitRow(row);

        void Metric(string symbol, string caption, TMP_Text number, float left, float w)
        {
            Place(card.Find(symbol), left, summaryTop + 9, 19, 19);
            Text(number.transform, left + 23, summaryTop, w - 28, 32, 22);
            Text(card.Find(caption), left + 23, summaryTop + 30, w - 26, 21, 13);
        }
    }

    public void FitBuckets()
    {
        if (unit <= 0 || view.Data == null) return;
        int count = view.Data.buckets.Length;
        float width = view.graph.rectTransform.rect.width / unit;
        if (width <= 0) return;
        for (int i = 0; i < count && i < view.xLabels.Length; i++)
        {
            var label = view.xLabels[i];
            // On a narrow year view label the quarters and the last month.
            // Every month still has its own bar and can be inspected by touch.
            bool quarters = count == 12 && width < 312;
            int stride = quarters ? 3 : count > 24 ? 5 : count == 24 ? 4 : 1;
            bool visible = i % stride == 0 || ((quarters || count == 24) && i == count - 1);
            label.gameObject.SetActive(visible);
            if (!visible) continue;
            var rect = label.rectTransform;
            float w = Mathf.Min(42, width / count * stride);
            rect.sizeDelta = new Vector2(w, 19) * unit;
            float center = (i + .5f) * width / count;
            rect.anchoredPosition = new Vector2(Mathf.Clamp(center, w * .5f - 9, width - w * .5f + 9) - center, -13) * unit;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            MobilePopupLayout.FitText(label, 11 * unit, 9 * unit);
        }
    }

    void FitRow(Button row)
    {
        TaskUIBuilder.Height((RectTransform)row.transform, 55 * unit);
        MobileTheme.Surface(row.image, 16 * unit, row.image.color);
        MobileTheme.Bounds(row.transform.Find("Swatch"), .035f, .4f, .11f, .84f);
        MobileTheme.Bounds(row.transform.Find("Text"), .13f, .33f, .66f, .94f);
        MobileTheme.Bounds(row.transform.Find("Duration"), .67f, .33f, .96f, .94f);
        MobileTheme.Bounds(row.transform.Find("TimeTrack"), .05f, .145f, .95f, .245f);
        var duration = row.transform.Find("Duration").GetComponent<TMP_Text>();
        duration.alignment = TextAlignmentOptions.MidlineRight;
        foreach (var label in row.GetComponentsInChildren<TMP_Text>(true))
            MobilePopupLayout.FitText(label, 15 * unit, 12 * unit);
    }

    void Place(Transform part, float x, float y, float w, float h)
        => MobilePopupLayout.Place(part, x * unit, y * unit, w * unit, h * unit);

    void Text(Transform part, float x, float y, float w, float h, float size,
        TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft)
    {
        var text = part.GetComponent<TMP_Text>();
        Place(part, x, y, w, h);
        text.alignment = align;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Ellipsis;
        MobilePopupLayout.FitText(text, size * unit, (size - 3) * unit);
    }

    void Circle(Button control, float x, float y)
    {
        Place(control.transform, x, y, 42, 42);
        MobileTheme.Circle(control.image, control == view.today || control == view.allTags
            ? control.image.color : MobileTheme.Mist);
        var icon = control.transform.Find("Icon");
        MobileTheme.Bounds(icon, .265f, .265f, .735f, .735f);
        if (control == view.close) icon.GetComponent<Image>().color = MobileTheme.Navy;
        MobileDesignTokens.MinimumHitArea(control.image, 48 * unit, 3 * unit);
    }
}
