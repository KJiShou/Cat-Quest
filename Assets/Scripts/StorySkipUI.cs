using UnityEngine;
using UnityEngine.UI;

public class StorySkipUI : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private Button skipButton;
    [SerializeField] private GameObject confirmationPanel;
    [SerializeField] private Button laterButton;
    [SerializeField] private Button yesButton;

    [Header("Story")]
    [SerializeField] private StoryController storyController;

    private float previousTimeScale = 1f;

    private void Start()
    {
        confirmationPanel.SetActive(false);

        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            var popup = (RectTransform)laterButton.transform.parent;
            popup.sizeDelta = new Vector2(1236, 690);
            MobileTheme.TintStates(skipButton);
            MobileTheme.Circle(skipButton.image, Color.white);
            skipButton.transform.Find("Icon").GetComponent<Image>().color = TaskUIBuilder.Ink;
            MobileTheme.Surface(popup.GetComponent<Image>(), 100, Color.white);
            var header = popup.Find("TopFrame");
            header.GetComponent<Image>().enabled = false;
            header.Find("Text_Title").GetComponent<TMPro.TMP_Text>().color = TaskUIBuilder.Ink;
            popup.Find("ImageGroup_TV").gameObject.SetActive(false);
            var info = popup.Find("Text_Info").GetComponent<TMPro.TMP_Text>();
            info.text = "Skip the story and go to your home?";
            info.fontSize = 60;
            info.color = MobileTheme.Navy;
            MobilePopupLayout.Place(info.transform, 90, 170, 1056, 182);
            MobilePopupLayout.Place(laterButton.transform, 84, 420, 514, 192);
            MobilePopupLayout.Place(yesButton.transform, 638, 420, 514, 192);
            laterButton.GetComponentInChildren<TMPro.TMP_Text>().text = "Go back";
            yesButton.GetComponentInChildren<TMPro.TMP_Text>().text = "Skip";
            foreach (var control in new[] { laterButton, yesButton })
            {
                MobileTheme.TintStates(control);
                MobileTheme.Pill(control.image, 192, control == yesButton ? MobileTheme.Action : MobileTheme.Mist);
                var label = control.GetComponentInChildren<TMPro.TMP_Text>();
                TaskUIBuilder.Stretch(label.rectTransform, 12, 12);
                label.color = TaskUIBuilder.Ink;
                MobilePopupLayout.FitText(label, 60, 50);
            }
            MobilePopupLayout.Apply(popup, preferredWidth: 370);
        }

        skipButton.onClick.AddListener(OpenConfirmation);
        laterButton.onClick.AddListener(CancelSkip);
        yesButton.onClick.AddListener(ConfirmSkip);
    }

    private void OpenConfirmation()
    {
        PlayClick(skipButton);
        SettingsAudio.Instance?.StopDialogue(storyController);
        confirmationPanel.SetActive(true);

        // Pause the story while confirmation is open
        previousTimeScale = Time.timeScale;
        Time.timeScale = 0f;
    }

    private void CancelSkip()
    {
        PlayClick(laterButton);
        confirmationPanel.SetActive(false);

        // Continue story
        Time.timeScale = previousTimeScale;
    }

    private void ConfirmSkip()
    {
        PlayClick(yesButton);
        confirmationPanel.SetActive(false);

        // Restore time before ending story
        Time.timeScale = previousTimeScale;

        if (storyController != null)
        {
            storyController.SkipStory();
        }
    }

    private void OnDestroy()
    {
        skipButton.onClick.RemoveListener(OpenConfirmation);
        laterButton.onClick.RemoveListener(CancelSkip);
        yesButton.onClick.RemoveListener(ConfirmSkip);

        // Safety
        if (Time.timeScale == 0f)
        {
            Time.timeScale = previousTimeScale;
        }
    }

    private static void PlayClick(Button button)
    {
        // Project feedback buttons already own their click sound.
        if (button && !button.GetComponent<JuicyButton>())
            SettingsAudio.EnsureInstance()?.PlayButtonClick();
    }
}
