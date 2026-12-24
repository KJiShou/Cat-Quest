using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A pooled list entry. Rebinding only changes the illustration, copy and action.
public sealed class PhoneTaskEmptyState : MonoBehaviour
{
    [SerializeField] RectTransform art;
    [SerializeField] Image accent;
    [SerializeField] Sprite pencil, search, hourglass;
    [SerializeField] TMP_Text heading, hint, actionLabel;
    [SerializeField] Button action;

    public static float Height => MobileDesignTokens.IsPortrait ? 252 : 140;

    public void Bind(TaskTab tab, bool filtered, bool caughtUp, float unit, UnityEngine.Events.UnityAction onAction)
    {
        bool history = tab == TaskTab.History;
        accent.sprite = filtered ? search : history ? hourglass : pencil;
        heading.text = filtered ? "No matching tasks" : history ? "No completed tasks yet"
            : caughtUp ? "All caught up!" : tab == TaskTab.Daily ? "No daily tasks yet"
            : tab == TaskTab.Today ? "Nothing planned for today" : "No tasks yet";
        hint.text = filtered ? "Try a different search or clear your filters."
            : history ? "Finished tasks will appear here."
            : caughtUp ? "Your cat has finished today's tasks."
            : tab == TaskTab.Daily ? "Choose a habit you want to repeat." : "Give your cat a goal to work on.";
        actionLabel.text = filtered ? "Clear filters" : history ? "View today" : "+ Add task";
        action.onClick.RemoveAllListeners();
        action.onClick.AddListener(onAction);

        bool tall = MobileDesignTokens.IsPortrait;
        TaskUIBuilder.Height((RectTransform)transform, Height * unit);
        float middle = tall ? .5f : .57f;
        Place(art, tall ? .5f : .18f, tall ? 28 : 26, 86, 86);
        Place(heading.rectTransform, middle, tall ? 123 : 7, tall ? 280 : 350, 29);
        Place(hint.rectTransform, middle, tall ? 152 : 35, tall ? 270 : 350, 38);
        Place((RectTransform)action.transform, middle, tall ? 199 : 79, 176, 50);
        MobilePopupLayout.FitText(heading, 20 * unit, 16 * unit);
        MobilePopupLayout.FitText(hint, 15 * unit, 13 * unit);
        MobilePopupLayout.FitText(actionLabel, 16 * unit, 14 * unit);
        MobileTheme.Pill(action.image, 50 * unit, MobileTheme.Action);
        MobileTheme.Lift(action.image, 3 * unit);

        void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(x, 1);
            rect.pivot = new Vector2(.5f, 1);
            rect.sizeDelta = new Vector2(width, height) * unit;
            rect.anchoredPosition = Vector2.down * (y * unit);
        }
    }
}
