using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TaskDatePicker : MonoBehaviour
{
    public Button dateButton;
    public TMP_Text dateLabel;
    public GameObject overlay;
    public RectTransform calendar;
    public TMP_Text monthLabel;
    public Button previousMonth;
    public Button nextMonth;
    public Button dismiss;
    public Button noDate;
    public TMP_Text noDateLabel;
    public bool embedded;
    [SerializeField] private bool useWhiteTodayLabel;
    public bool HasDate { get; private set; } = true;
    public event Action DateCleared;
    public Button[] days;
    public int year = 2024;
    public int month = 8;
    public int day = 4;

    public event Action<DateTime> DateSelected;
    private DateTime displayedMonth;
    private DateTime firstGridDay;
    private readonly Color ink = new Color32(20, 45, 77, 255);

    public DateTime SelectedDate => new DateTime(year, month, day);
    public void LoadValue(DateTime value, bool hasDate = true)
    {
        year = value.Year; month = value.Month; day = value.Day;
        HasDate = hasDate;
        RefreshLabel();
        if (embedded) { displayedMonth = new DateTime(year, month, 1); RefreshCalendar(); }
    }

    private void Awake()
    {
        dateButton.onClick.AddListener(Open);
        if (noDate) noDate.onClick.AddListener(() =>
        {
            HasDate = false;
            RefreshLabel();
            overlay.SetActive(false);
            if (embedded) RefreshCalendar(); else dateButton.Select();
            DateCleared?.Invoke();
        });
        dismiss.onClick.AddListener(() => overlay.SetActive(false));
        (dismiss.GetComponent<JuicyButton>()??dismiss.gameObject.AddComponent<JuicyButton>()).enabled=false;
        // The calendar's Button only catches background clicks. Animate its controls, not the panel.
        if (calendar.TryGetComponent<Button>(out var background))
            (background.GetComponent<JuicyButton>()??background.gameObject.AddComponent<JuicyButton>()).enabled=false;
        previousMonth.onClick.AddListener(() => ChangeMonth(-1));
        nextMonth.onClick.AddListener(() => ChangeMonth(1));
        for (int i = 0; i < days.Length; i++)
        {
            int index = i;
            days[i].onClick.AddListener(() => SelectDate(firstGridDay.AddDays(index)));
        }
        RefreshLabel();
    }

    void RefreshLabel() => dateLabel.text = HasDate ? SelectedDate.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : "No date";

    public void Open()
    {
        displayedMonth = new DateTime(year, month, 1);
        if (embedded) { RefreshCalendar(); return; }
        overlay.SetActive(true);
        overlay.transform.SetAsLastSibling();
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            if (dismiss.image) dismiss.image.color = MobileTheme.Scrim;
            MobileTheme.Surface(calendar.GetComponent<Image>(), 26, Color.white);
            MobileTheme.Circle(previousMonth.image, MobileTheme.Mist);
            MobileTheme.Circle(nextMonth.image, MobileTheme.Mist);
            if (noDate) MobileTheme.Pill(noDate.image, 32, MobileTheme.Mist);
        }
        RefreshCalendar();
        Canvas.ForceUpdateCanvases();
        if (MobilePopupLayout.Apply(calendar, bottomSheet: true)) return;
        var canvas = dateButton.GetComponentInParent<Canvas>().rootCanvas;
        var overlayRect = (RectTransform)overlay.transform;
        var corners = new Vector3[4];
        dateButton.GetComponent<RectTransform>().GetWorldCorners(corners);
        var screen = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, corners[0]);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(overlayRect, screen, canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, out var point);
        var bounds = overlayRect.rect;
        float x = Mathf.Clamp(point.x, bounds.xMin + 12, bounds.xMax - calendar.rect.width - 12);
        float y = point.y - 8;
        if (y - calendar.rect.height < bounds.yMin + 12) y = point.y + dateButton.GetComponent<RectTransform>().rect.height + calendar.rect.height + 8;
        y = Mathf.Clamp(y, bounds.yMin + calendar.rect.height + 12, bounds.yMax - 12);
        calendar.localPosition = new Vector3(x, y, 0);
    }

    private void ChangeMonth(int offset)
    {
        if ((offset < 0 && displayedMonth.Year == 1 && displayedMonth.Month == 1)
            || (offset > 0 && displayedMonth.Year == 9999 && displayedMonth.Month == 12)) return;
        displayedMonth = displayedMonth.AddMonths(offset);
        RefreshCalendar();
    }

    private void RefreshCalendar()
    {
        monthLabel.text = displayedMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        int leadingDays = ((int)displayedMonth.DayOfWeek + 6) % 7;
        firstGridDay = displayedMonth.AddDays(-leadingDays);
        var today = DateTime.Today;
        for (int i = 0; i < days.Length; i++)
        {
            bool inRange = (DateTime.MaxValue.Date - firstGridDay).Days >= i;
            days[i].gameObject.SetActive(inRange);
            if (!inRange) continue;
            var date = firstGridDay.AddDays(i);
            var label = days[i].GetComponentInChildren<TMP_Text>();
            label.text = date.Day.ToString();
            bool selected = HasDate && date == SelectedDate;
            bool isToday = date == today;
            bool highlightToday = isToday && useWhiteTodayLabel;
            days[i].GetComponent<Image>().color = selected ? new Color32(0, 156, 246, 255)
                : highlightToday ? ink
                : isToday ? new Color32(186, 247, 255, 255) : new Color32(244, 248, 255, 255);
            label.color = selected || highlightToday ? Color.white
                : isToday || date.Month == displayedMonth.Month ? ink : new Color32(167, 182, 200, 255);
            if (!embedded && MobileMainNavigation.UseAdaptiveLayout)
            {
                MobileTheme.Pill(days[i].image, 30, selected || highlightToday ? MobileTheme.Navy
                    : isToday ? MobileTheme.Sky : Color.clear);
                if (date.Month != displayedMonth.Month && !selected && !isToday) label.color = MobileTheme.Muted;
            }
        }
    }

    public void SelectDate(DateTime date)
    {
        LoadValue(date);
        overlay.SetActive(false);
        if (!embedded) dateButton.Select();
        DateSelected?.Invoke(date);
    }

    private void OnDisable()
    {
        if (overlay) overlay.SetActive(false);
    }
}
