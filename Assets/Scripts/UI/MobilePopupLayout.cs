using UnityEngine;
using UnityEngine.UI;

// Fits an existing popup card inside the Android safe area while its owning
// controller continues to manage the backdrop, callbacks and focus.
[DisallowMultipleComponent]
public sealed class MobilePopupLayout : MonoBehaviour
{
    private RectTransform card;
    private RectTransform parent;
    private Canvas canvas;
    private MobileMainNavigation navigation;
    private Vector3 authoredScale;
    private Vector2 authoredSize;
    private bool bottomSheet;
    private float preferredWidth;
    private RectTransform prompt, input, submit;
    private Vector2 fullSize;
    private readonly System.Collections.Generic.List<GameObject> hidden = new();
    private readonly System.Collections.Generic.List<(RectTransform field, Vector2 size, Vector2 position)> moved = new();

    // The name and tag forms use the same labelled input and primary action.
    // Keep both full size above short keyboards, using their original controls
    // and callbacks. The full dialog comes back when the keyboard closes.
    internal static void ApplyInput(RectTransform popup, float width, Transform label, Transform field, Transform action)
    {
        if (!Apply(popup, preferredWidth: width)) return;
        var layout = popup.GetComponent<MobilePopupLayout>();
        layout.prompt = (RectTransform)label;
        layout.input = (RectTransform)field;
        layout.submit = (RectTransform)action;
        layout.Fit();
    }

    private void ShowInputRow()
    {
        if (moved.Count != 0) return;
        fullSize = card.sizeDelta;
        foreach (RectTransform child in card)
        {
            if (child == input || child == prompt || child == submit)
                moved.Add((child, child.sizeDelta, child.anchoredPosition));
            else if (child.gameObject.activeSelf)
            {
                hidden.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }
        }
        float w = fullSize.x;
        card.sizeDelta = new Vector2(w, .245f * w);
        Place(prompt, .04f * w, .008f * w, .92f * w, .076f * w);
        Place(input, .025f * w, .09f * w, .616f * w, .13f * w);
        Place(submit, .66f * w, .09f * w, .315f * w, .13f * w);
    }

    private void RestoreInputForm()
    {
        if (moved.Count == 0) return;
        card.sizeDelta = fullSize;
        foreach (var original in moved)
        {
            original.field.sizeDelta = original.size;
            original.field.anchoredPosition = original.position;
        }
        moved.Clear();
        foreach (var child in hidden) if (child) child.SetActive(true);
        hidden.Clear();
    }

    private void OnDisable() => RestoreInputForm();

    public static bool Apply(RectTransform popup, bool bottomSheet = false, float preferredWidth = 0)
    {
        if (!MobileMainNavigation.UseAdaptiveLayout || !popup) return false;
        var layout = popup.GetComponent<MobilePopupLayout>();
        if (!layout)
        {
            layout = popup.gameObject.AddComponent<MobilePopupLayout>();
            layout.card = popup;
            var owner = popup.GetComponentInParent<Canvas>(true);
            layout.canvas = owner ? owner.rootCanvas : null;
            if (layout.canvas) layout.navigation = layout.canvas.GetComponentInChildren<MobileMainNavigation>(true);
            layout.authoredScale = popup.localScale;
        }
        var currentParent = popup.parent as RectTransform;
        if (layout.parent != currentParent)
        {
            layout.parent = currentParent;
            layout.authoredSize = Vector2.zero;
        }
        layout.bottomSheet = bottomSheet;
        layout.preferredWidth = preferredWidth;
        layout.Fit();
        return true;
    }

    private void LateUpdate() => Fit();

    // TMP owns the temporary popup, blocker, scrolling and dismissal.
    // Only restyle that instance so another field can reuse the template.
    internal static void ShowChoices(RectTransform list, float units)
    {
        if (!list.TryGetComponent<ScrollRect>(out var scroll)) return;
        var blocker = list.GetComponentInParent<Canvas>().rootCanvas.transform.Find("Blocker");
        if (blocker && blocker.TryGetComponent<Image>(out var scrim))
            scrim.color = MobileTheme.Scrim;
        MobileTheme.Surface(list.GetComponent<Image>(), 24 * units, Color.white);
        if (scroll.verticalScrollbar)
        {
            // AutoHideAndExpandViewport would drive the viewport back to the
            // square edges of the dropdown, covering its rounded corners.
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            var bar = (RectTransform)scroll.verticalScrollbar.transform;
            bar.anchorMin = Vector2.right;
            bar.anchorMax = Vector2.one;
            bar.offsetMin = new Vector2(-10, 20) * units;
            bar.offsetMax = new Vector2(-5, -20) * units;
        }
        TaskUIBuilder.Stretch(scroll.viewport, 10 * units, 10 * units, 10 * units, 10 * units);
        Apply(list, bottomSheet: true);
    }

    // Keep the prefab's pivot (some controls animate about it). Measurements
    // are local to the popup and start at its top-left corner.
    internal static void Place(Transform control, float x, float y, float width, float height)
    {
        var rect = (RectTransform)control;
        rect.anchorMin = rect.anchorMax = Vector2.up;
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x + rect.pivot.x * width, -y - (1 - rect.pivot.y) * height);
    }

    internal static void FitText(TMPro.TMP_Text label, float size, float minimum)
    {
        label.enableAutoSizing = true;
        label.fontSizeMax = size;
        label.fontSizeMin = minimum;
    }

    private void Fit()
    {
        if (!parent || card.parent != parent || !canvas) return;
        var safe = Screen.safeArea;
        float keyboardHeight = MobileKeyboard.Height;
        if (keyboardHeight > 0)
            safe.yMin = Mathf.Clamp(keyboardHeight, safe.yMin, safe.yMax);
        else if (bottomSheet && navigation && navigation.IsCompact)
            safe.yMin = Mathf.Min(safe.yMax, safe.yMin + navigation.ContentBottom * canvas.scaleFactor);
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.min, camera, out var min)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, safe.max, camera, out var max)) return;

        Vector2 area = max - min;
        float units = MobileDesignTokens.Dp(1, MobileMainNavigation.DisplayDensity, canvas.scaleFactor);
        float inset = MobileDesignTokens.PopupInset * units;
        if (input)
        {
            if (keyboardHeight > 0 && area.y < 260 * units)
            {
                ShowInputRow();
                inset = 6 * units;
            }
            else RestoreInputForm();
        }
        float margin = inset * 2;
        if (area.x <= margin || area.y <= margin) return;

        // TMP's dropdown list can finish sizing itself after it is activated.
        if (!bottomSheet || authoredSize == Vector2.zero) authoredSize = card.rect.size;
        if (authoredSize.x <= 0 || authoredSize.y <= 0) return;
        var size = Vector2.Scale(authoredSize, new Vector2(authoredScale.x, authoredScale.y));
        float target = preferredWidth > 0 ? preferredWidth * units / size.x : bottomSheet ? units : 1;
        float scale = Mathf.Min(target, (area.x - margin) / size.x, (area.y - margin) / size.y);
        if (bottomSheet && card.TryGetComponent<ScrollRect>(out var scroll))
        {
            // A scrollable sheet grows its viewport while retaining row/text scale.
            scale = Mathf.Min(1, (area.x - margin) / size.x);
            float contentHeight = Mathf.Min(scroll.content.rect.height + 24 * units,
                Mathf.Max(size.y, MobileDesignTokens.BottomSheetMinHeight * units));
            float height = Mathf.Min((area.y - margin) / scale, contentHeight);
            card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height / authoredScale.y);
            size.y = height;
        }
        card.localScale = authoredScale * scale;
        var center = (min + max) * .5f;
        if (bottomSheet) center.y = min.y + inset + size.y * scale * .5f;
        var pivot = Vector2.Scale(size * scale, card.pivot - Vector2.one * .5f);
        card.localPosition = new Vector3(center.x + pivot.x, center.y + pivot.y, card.localPosition.z);
    }
}
