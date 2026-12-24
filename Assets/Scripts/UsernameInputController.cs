using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class UsernameInputController : MonoBehaviour
{
    [Header("Username UI")]
    [SerializeField] private GameObject usernamePanel;
    [SerializeField] private TMP_InputField usernameInput;
    [SerializeField] private TMP_Text errorText;

    [Header("Story")]
    [SerializeField] private StoryController storyController;
    [SerializeField] private GameObject skipButton;

    [Header("Existing Player")]
    [SerializeField] private string existingPlayerScene = "CharacterHome";

    private Button confirmButton;
    private bool canConfirm;

    private void Awake()
    {
        confirmButton = usernamePanel.GetComponentInChildren<Button>(true);
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            // The original popup uses a centered, point-sized parent for desktop.
            // Its dimmer should cover the whole phone, even above the keyboard.
            TaskUIBuilder.Stretch((RectTransform)usernamePanel.transform);
            var popup = (RectTransform)usernameInput.transform.parent;
            popup.sizeDelta = new Vector2(1236, 842);
            var heading = popup.Find("Text_Title").GetComponent<TMP_Text>();
            heading.text = "What should we call you?";
            heading.fontSize = 65;
            heading.color = TaskUIBuilder.Ink;
            MobilePopupLayout.Place(heading.transform, 58, 74, 1120, 106);
            MobilePopupLayout.Place(usernameInput.transform, 96, 218, 1044, 182);
            usernameInput.restoreOriginalTextOnEscape = false;
            MobileTheme.Surface(usernameInput.GetComponent<Image>(), 78, MobileTheme.Sky);
            MobileTheme.Surface(usernameInput.transform.Find("InnerFrame").GetComponent<Image>(), 72, Color.white);
            usernameInput.textComponent.color = TaskUIBuilder.Ink;
            usernameInput.textComponent.fontSize = 62;
            if (usernameInput.placeholder is TMP_Text hint)
            {
                hint.text = "Your name";
                hint.fontSize = 62;
                hint.color = MobileTheme.Muted;
            }
            MobilePopupLayout.Place(errorText.transform, 64, 414, 1108, 136);
            errorText.fontSize = 54;
            MobilePopupLayout.Place(confirmButton.transform, 168, 570, 900, 190);
            MobileTheme.TintStates(confirmButton);
            MobileTheme.Pill(confirmButton.image, 190, MobileTheme.Action);
            MobileTheme.Lift(confirmButton.image, 10);
            var label = confirmButton.GetComponentInChildren<TMP_Text>();
            TaskUIBuilder.Stretch(label.rectTransform, 20, 20);
            label.color = TaskUIBuilder.Ink;
            label.text = "Start";
            label.fontSize = 62;
            MobilePopupLayout.ApplyInput(popup, 370, heading.transform, usernameInput.transform, confirmButton.transform);
        }
        SetConfirmationAvailable(false);
    }

    private async void Start()
    {
        skipButton.SetActive(false);
        SetMessage("Opening your save...", isError: false);
        try
        {
            var manager = GameDataManager.EnsureInstance();
            var ready = await manager.Ready;
            if (!this) return;
            if (!ready.Succeeded)
            {
                ShowOpenError(ready.Message);
                return;
            }

            if (manager.HasUsername())
            {
                SceneManager.LoadScene(existingPlayerScene);
                return;
            }

            SetMessage("");
            SetConfirmationAvailable(true);
            // Android's first full-screen prompt can own the window at launch.
            // Let the first tap focus the field once the prompt is gone.
            if (!MobileMainNavigation.UseAdaptiveLayout) usernameInput.ActivateInputField();
        }
        catch (Exception error)
        {
            if (!this) return;
            Debug.LogException(error, this);
            ShowOpenError(null);
        }
    }

    public async void ConfirmUsername()
    {
        if (!canConfirm) return;
        string username = usernameInput.text.Trim();
        if (string.IsNullOrWhiteSpace(username))
        {
            SetMessage("Please enter your name.");
            return;
        }

        if (username.Length > 20)
        {
            SetMessage("Name must be 20 characters or fewer.");
            return;
        }

        SetConfirmationAvailable(false);
        SetMessage("Saving your name...", isError: false);
        var manager = GameDataManager.Instance;
        OperationResult<bool> saved;
        try
        {
            saved = await manager.SetUsernameAsync(username);
        }
        catch (Exception error)
        {
            if (!this) return;
            Debug.LogException(error, this);
            ShowWriteError(null);
            SetConfirmationAvailable(manager && manager.IsReady);
            return;
        }

        if (!this) return;
        if (!saved.Succeeded || !manager.IsReady)
        {
            ShowWriteError(saved.Message);
            SetConfirmationAvailable(manager.IsReady);
            return;
        }

        usernamePanel.SetActive(false);
        skipButton.SetActive(true);
        storyController.StartStory();
    }

    private void SetConfirmationAvailable(bool available)
    {
        canConfirm = available;
        usernameInput.interactable = available;
        if (confirmButton) confirmButton.interactable = available;
    }

    private void SetMessage(string message, bool isError = true)
    {
        if (!errorText) return;
        if (MobileMainNavigation.UseAdaptiveLayout)
            errorText.color = isError ? MobileTheme.DangerInk : MobileTheme.Muted;
        errorText.text = message;
    }

    private void ShowOpenError(string message)
    {
        SetMessage(AppPlatform.Browser
            ? "Cannot open save. Check storage or app version."
            : message ?? "Could not open your save. Restart Cat Quest to retry.");
    }

    private void ShowWriteError(string message)
    {
        SetMessage(message ?? (AppPlatform.Browser
            ? "Could not save. Check available browser storage."
            : "Could not save your name. Please try again."));
    }
}
