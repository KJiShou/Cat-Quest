using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Size tabs from the available content width, including during sidebar animation.
[ExecuteAlways]
public sealed class TaskTabsLayout : MonoBehaviour
{
    public TaskSystemUI owner;
    float lastWidth = -1;
    float lastUnits;
    readonly string[] lastCounts = new string[5];
    bool phone;
    Sprite barSprite;
    Color barColor;
    float barScale;
    public void SetPhone(bool enabled)
    {
        if (phone == enabled) return;
        var frame = GetComponent<Image>();
        if (enabled)
        {
            barSprite = frame.sprite;
            barColor = frame.color;
            barScale = frame.pixelsPerUnitMultiplier;
        }
        else
        {
            frame.sprite = barSprite;
            frame.color = barColor;
            frame.pixelsPerUnitMultiplier = barScale;
            foreach (var button in owner.tabButtons)
            {
                button.image.sprite = null;
                button.image.color = Color.clear;
            }
        }
        phone = enabled;
        lastWidth = -1;
        Apply();
    }
    void OnEnable() { lastWidth = -1; }
    void LateUpdate() => Apply();

    public void Apply()
    {
        if (!owner || owner.tabButtons == null || owner.tabButtons.Length != 5) return;
        var bar = (RectTransform)transform;
        float width = bar.rect.width;
        if (width <= 0) return;
        bool countsChanged = false;
        for (int i = 0; i < lastCounts.Length; i++)
        {
            string count = owner.tabCounts[i] ? owner.tabCounts[i].text ?? "" : "";
            if (lastCounts[i] != count) { lastCounts[i] = count; countsChanged = true; }
        }
        float units = MobileDesignTokens.Units(bar);
        if (Mathf.Abs(width-lastWidth) < .1f && Mathf.Approximately(units, lastUnits) && !countsChanged) return;
        lastUnits = units;
        lastWidth = width;
        var barLayout = GetComponent<HorizontalLayoutGroup>(); if (barLayout) barLayout.enabled = false;
        int columns = phone ? 3 : 5;
        float cell = width / columns;
        bool stacked = !phone && cell < 205;
        float height = Mathf.Max(stacked ? 96 : 64, MobileDesignTokens.ListRowHeight * units);
        if (phone) MobileTheme.Pill(GetComponent<Image>(), height, new Color32(249, 252, 255, 236));
        // The page previously distributed spare height to the tab header as well
        // as the task list, leaving a tall empty area at different aspect ratios.
        var header=(RectTransform)bar.parent;
        TaskUIBuilder.Height(header,height);
        var headerLayout=header.GetComponent<HorizontalLayoutGroup>();
        if(headerLayout)headerLayout.childForceExpandHeight=false;
        var pageLayout=header.parent.GetComponent<VerticalLayoutGroup>();
        if(pageLayout)pageLayout.childForceExpandHeight=false;
        var content=header.parent.Find("Top");
        if(content) {
            var fill=content.GetComponent<LayoutElement>()??content.gameObject.AddComponent<LayoutElement>();
            fill.minHeight=0;fill.preferredHeight=0;fill.flexibleHeight=1;
        }
        TaskUIBuilder.Height(bar,height);
        bar.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
        if (units > 0) owner.tabLabels[(int)TaskTab.Daily].text = "Daily";
        float iconSize = units > 0 ? Mathf.Min(30 * units, height * .43f) : stacked ? 36 : 40;
        if (phone) iconSize = 19 * units;
        float fontSize = stacked ? 24 : 25;
        // All captions share one font size; History never scales independently.
        for (int i=0; i<columns; i++)
        {
            var label = owner.tabLabels[i];
            label.enableAutoSizing = false; label.fontSize = fontSize;
            float available = stacked ? cell-16 : cell-iconSize-28-36;
            float preferred = label.GetPreferredValues(label.text).x;
            if (preferred > available) fontSize = Mathf.Min(fontSize,label.fontSize*Mathf.Max(1,available)/preferred);
        }
        fontSize = Mathf.Max(14, fontSize);
        if (units > 0) fontSize = Mathf.Max(fontSize, MobileDesignTokens.FontCaption * units);
        if (phone) fontSize = Mathf.Min(15.5f * units, cell * .151f);
        for (int i=0; i<5; i++)
        {
            var tab = (RectTransform)owner.tabButtons[i].transform;
            tab.gameObject.SetActive(i < columns);
            if (i >= columns) continue;
            var layout = tab.GetComponent<HorizontalLayoutGroup>(); if (layout) layout.enabled = false;
            tab.localScale = Vector3.one;
            tab.anchorMin = new Vector2(i/(float)columns,0); tab.anchorMax = new Vector2((i+1)/(float)columns,1);
            tab.offsetMin = tab.offsetMax = Vector2.zero;
            if (phone)
            {
                var offset = Vector2.one * (4 * units);
                tab.offsetMin = offset;
                tab.offsetMax = -offset;
                var face = owner.tabButtons[i].image;
                MobileTheme.Pill(face, height - 8 * units, i == (int)owner.CurrentTab ? MobileTheme.Navy : Color.clear);
                MobileDesignTokens.MinimumHitArea(face, 48 * units, 2 * units);
            }
            var icon = tab.Find("Icon").GetComponent<Image>();
            icon.preserveAspect = true;
            var label = owner.tabLabels[i];
            label.fontSize = fontSize; label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            var badge = (RectTransform)owner.tabCounts[i].transform.parent;
            if(phone) badge.gameObject.SetActive(false);
            float badgeSize = Mathf.Max(26,owner.tabCounts[i].GetPreferredValues(owner.tabCounts[i].text).x+12);
            owner.tabCounts[i].fontSize=Mathf.Max(18, 12 * units);owner.tabCounts[i].enableAutoSizing=false;
            owner.tabCounts[i].alignment=TextAlignmentOptions.Center;
            TaskUIBuilder.Stretch(owner.tabCounts[i].rectTransform);
            if (stacked)
            {
                Box(icon.rectTransform,cell/2,(units > 0 ? height*.68f : height-24),iconSize,iconSize);
                Box(label.rectTransform,cell/2,(units > 0 ? height*.22f : 22),cell-16,(units > 0 ? height*.42f : 30));
                Box(badge,units > 0 ? Mathf.Min(cell-badgeSize/2,cell/2+iconSize/2+badgeSize/2) : cell/2+iconSize/2+18,
                    units > 0 ? height*.68f : height-24,badgeSize,Mathf.Max(26, 16 * units));
            }
            else
            {
                float caption = label.GetPreferredValues(label.text).x+2;
                float group = iconSize+10+caption+(!phone && i<3 ? 10+badgeSize : 0);
                float left = (cell-group)/2 - (phone ? 4 * units : 0);
                float middle = height/2 - (phone ? 4 * units : 0);
                Box(icon.rectTransform,left+iconSize/2,middle,iconSize,iconSize);
                Box(label.rectTransform,left+iconSize+10+caption/2,middle,caption,phone ? height*.75f : 40);
                Box(badge,left+iconSize+10+caption+10+badgeSize/2,height/2,badgeSize,26);
            }
            var focus = (RectTransform)owner.tabFocus[i].transform;
            focus.anchorMin = new Vector2(.12f,0);focus.anchorMax = new Vector2(.88f,0);
            focus.pivot = new Vector2(.5f,0);focus.offsetMin = Vector2.zero;focus.offsetMax = new Vector2(0,4);
        }
        int divider=0;
        foreach(Transform child in transform)
            if(child.name.StartsWith("Line")) {
                var line=(RectTransform)child;divider++;
                line.gameObject.SetActive(!phone && divider < columns);
                line.anchorMin=line.anchorMax=new Vector2(divider/(float)columns,.5f);
                line.pivot=new Vector2(.5f,.5f);line.anchoredPosition=Vector2.zero;line.sizeDelta=new Vector2(2,height-20);
                var image=line.GetComponent<Image>();if(image)image.raycastTarget=false;
            }
    }
    static void Box(RectTransform rect,float x,float y,float width,float height)
    {
        rect.anchorMin=rect.anchorMax=Vector2.zero;rect.pivot=new Vector2(.5f,.5f);
        rect.anchoredPosition=new Vector2(x,y);rect.sizeDelta=new Vector2(width,height);
    }
}
