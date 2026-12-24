using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// A serialized SimpleCasual message frame. Only the notice itself receives clicks.
public sealed class TaskResultNotice : MonoBehaviour, IPointerClickHandler
{
    public TMP_Text message;
    public CanvasGroup fade;
    public NotificationReveal reveal;
    float elapsed;
    MobileMainNavigation mobileNavigation;
    LevelUpCelebrationUI celebration;
    bool WaitingForLevelUp => celebration && (celebration.IsShowing || celebration.PendingCount > 0);
    RectTransform rect;
    Vector2 restingPosition;
    float lastUnits, lastWidth;
    void Awake()
    {
        rect = (RectTransform)transform;
        restingPosition = rect.anchoredPosition;
        if (MobileMainNavigation.UseAdaptiveLayout && transform.parent)
        {
            mobileNavigation = transform.parent.GetComponentInChildren<MobileMainNavigation>(true);
            celebration = transform.parent.GetComponentInChildren<LevelUpCelebrationUI>(true);
        }
    }
    public void Show(string text)
    {
        gameObject.SetActive(true);
        message.text = text; elapsed = 0;
        ApplyBottomInset();
        if(reveal)reveal.Play();
        Present(0);
        transform.SetAsLastSibling();
    }
    public void Dismiss() { gameObject.SetActive(false); }
    public void OnPointerClick(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) Dismiss(); }
    void Update() => Present(Time.unscaledDeltaTime);
    void Present(float deltaTime)
    {
        // A task can also trigger a level-up. Keep the result readable after
        // Continue and never intercept touches on the celebration.
        if (WaitingForLevelUp)
        {
            fade.alpha = 0;
            fade.blocksRaycasts = false;
            return;
        }
        if (celebration) fade.blocksRaycasts = true;
        elapsed += deltaTime;
        if (elapsed >= 4f) { Dismiss(); return; }
        float t = UiMotion.Reduced ? 1 : Mathf.Clamp01(elapsed / .28f);
        fade.alpha = Mathf.Clamp01(t * 3) * Mathf.Clamp01((4f - elapsed) / .3f);
    }
    void LateUpdate() => ApplyBottomInset();
    void ApplyBottomInset()
    {
        if (!mobileNavigation) return;
        var position = restingPosition;
        if (mobileNavigation.IsCompact)
        {
            float u = MobileDesignTokens.Units(rect);
            float density = MobileMainNavigation.DisplayDensity;
            var safe = Screen.safeArea;
            bool list = mobileNavigation.ShowingTaskList;
            bool besideToolbar = list && safe.width > safe.height;
            float width = Mathf.Min(410, safe.width / density - (besideToolbar ? 182 : 28));
            if (!Mathf.Approximately(lastUnits, u) || !Mathf.Approximately(lastWidth, width))
            {
                lastUnits = u;
                lastWidth = width;
                if (reveal) reveal.Settle();
                rect.sizeDelta = new Vector2(width, 54) * u;
                MobileTheme.Pill(GetComponent<Image>(), 54 * u, MobileTheme.Navy);
                TaskUIBuilder.Stretch(message.rectTransform, 18*u, 18*u, 4*u, 4*u);
                MobilePopupLayout.FitText(message, 14 * u, 12 * u);
                message.color = Color.white;
                if (reveal) reveal.CaptureLayout();
            }
            // Use the wide task heading in landscape. Elsewhere leave the
            // detail actions and bottom navigation accessible while saving.
            position = besideToolbar
                ? new Vector2((safe.xMin - Screen.width * .5f) / density + 14 + width * .5f, safe.yMax / density - 58) * u
                : new Vector2((safe.center.x - Screen.width * .5f) / density * u,
                    mobileNavigation.ContentBottom + (safe.yMin / density + (list ? 10 : 76)) * u);
        }
        if (rect.anchoredPosition != position) rect.anchoredPosition = position;
    }
    void OnApplicationFocus(bool focused)
    {
        // Android briefly loses focus on rotation. A queued result has not
        // been shown yet and still belongs to the active celebration.
        if (!focused && !WaitingForLevelUp) Dismiss();
    }
    void OnDisable() { elapsed = 0; fade.alpha = 0; }
}
