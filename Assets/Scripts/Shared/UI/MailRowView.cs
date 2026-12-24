using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MailRowView : MonoBehaviour
{
    [SerializeField] Button button, primary, delete;
    [SerializeField] TMP_Text title, label, primaryLabel;
    [SerializeField] MailRewardIcons rewards;
    [SerializeField] Image letterIcon;
    [SerializeField] Sprite mailIcon, updateIcon;
    [SerializeField] Image surface;

    void Awake()
    {
        primaryLabel.textWrappingMode = TextWrappingModes.NoWrap;
        primaryLabel.enableAutoSizing = true;
        primaryLabel.fontSizeMax = primaryLabel.fontSize;
        primaryLabel.fontSizeMin = 30;
        if (!MobileMainNavigation.UseAdaptiveLayout) return;
        // The full letter keeps its reward breakdown and two-step deletion.
        // Leave one quick action in the scrolling list.
        delete.gameObject.SetActive(false);
        rewards.gameObject.SetActive(false);
        var layout = GetComponent<LayoutElement>();
        layout.minWidth = 0;
        layout.preferredWidth = 750;
        layout.preferredHeight = 222;
        MobilePopupLayout.Place(letterIcon.transform.parent, 16, 55, 112, 112);
        letterIcon.rectTransform.sizeDelta = Vector2.one * 92;
        MobilePopupLayout.Place(title.transform, 144, 22, 394, 112);
        MobilePopupLayout.Place(label.transform, 144, 137, 394, 56);
        title.textWrappingMode = TextWrappingModes.Normal;
        title.overflowMode = label.overflowMode = TextOverflowModes.Ellipsis;
        MobilePopupLayout.Place(primary.transform, 542, 55, 198, 112);
        TaskUIBuilder.Stretch(primaryLabel.rectTransform, 8, 8);
        MobileTheme.TintStates(button);
        MobileTheme.TintStates(primary);
        MobileTheme.Circle(letterIcon.transform.parent.GetComponent<Image>(), Color.white);
        title.color = TaskUIBuilder.Ink;
        label.color = MobileTheme.Navy;
        MobilePopupLayout.FitText(primaryLabel, 40, 31);
    }

    internal Button Control => button;

    internal Button Primary => primary;

    internal Button Delete => delete;

    internal void Display(string heading, string preview, RewardAmounts attachments, string action, bool unread, bool available, bool update)
    {
        title.text = heading;
        label.text = preview;
        rewards.Display(attachments);
        letterIcon.sprite = update ? updateIcon : mailIcon;
        primaryLabel.text = action;
        primary.interactable = available;
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            MobileTheme.Surface(surface, 54, unread ? MobileTheme.Mist : Color.white);
            MobileTheme.Pill(primary.image, 112, available ? MobileTheme.Action : MobileTheme.Mist);
            primaryLabel.color = available ? TaskUIBuilder.Ink : MobileTheme.Muted;
        }
        else surface.color = unread ? new Color32(196, 240, 250, 255) : Color.white;
    }
}
