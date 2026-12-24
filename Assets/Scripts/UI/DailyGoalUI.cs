using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class DailyGoalUI : MonoBehaviour
{
    public DailyRewardGoal goal;
    public TMP_Text progress, claimLabel, feedback;
    public Slider progressBar;
    public Button claim;
    public GameObject inProgress;
    public TMP_Text inProgressLabel;
    public TMP_Text experienceReward, fishReward;
    [SerializeField] private TMP_Text ticketReward;
    public Image rowBackground, progressFill;
    public Sprite inProgressSprite, completedSprite;
    public Sprite inProgressFillSprite, completedFillSprite;
    private SqlitePlayerService service;
    private TMP_Text taskHeading;
    private bool phoneLayout;

    internal void LayoutMobile(float unit)
    {
        phoneLayout = true;
        bool first = goal == DailyRewardGoal.ThreeQuests;
        float bottom = first ? .46f : .037f;
        MobileTheme.Bounds(transform, .038f, bottom, .962f, bottom + .398f);
        MobileTheme.Surface(rowBackground, 19 * unit, MobileTheme.Mist);
        var emblem = transform.Find("IconFrame").GetComponent<Image>();
        MobileTheme.Circle(emblem, Color.white);
        MobileTheme.Bounds(emblem.transform, .036f, .54f, .20f, .91f);
        MobileTheme.Bounds(emblem.transform.Find("Icon"), .15f, .15f, .85f, .85f);
        var title = transform.Find("Text_Info").GetComponent<TMP_Text>();
        MobileTheme.Bounds(title.transform, .23f, .687f, .97f, .97f);
        MobilePopupLayout.FitText(title, 16 * unit, 13 * unit);
        title.color = TaskUIBuilder.Ink;
        MobileTheme.Bounds(progressBar.transform, .23f, .564f, .662f, .634f);
        MobileTheme.Bounds(progress.transform, .673f, .47f, .96f, .725f);
        MobilePopupLayout.FitText(progress, 14 * unit, 11 * unit);
        progress.color = MobileTheme.Navy;
        MobileTheme.Bounds(claim.transform, .536f, .06f, .962f, .45f);
        MobileTheme.Bounds(inProgress.transform, .536f, .06f, .962f, .45f);
        MobileTheme.Pill(claim.image, 48 * unit, MobileTheme.Action);
        MobileTheme.Pill(inProgress.GetComponent<Image>(), 48 * unit, Color.white);
        foreach (var text in new[] { claimLabel, inProgressLabel })
        {
            TaskUIBuilder.Stretch(text.rectTransform, 3 * unit, 3 * unit);
            MobilePopupLayout.FitText(text, 14 * unit, 12 * unit);
            text.color = text == claimLabel ? TaskUIBuilder.Ink : MobileTheme.Muted;
        }
        Reward(transform.Find("Icon_Coin"), experienceReward, .107f);
        Reward(transform.Find("Fish"), fishReward, .255f);
        if (ticketReward)
        {
            TaskUIBuilder.Stretch((RectTransform)ticketReward.transform.parent);
            Reward(ticketReward.transform.parent.Find("Boss Ticket Icon"), ticketReward, .402f);
        }
        if (service != null) Refresh();

        void Reward(Transform icon, TMP_Text number, float center)
        {
            MobileTheme.Bounds(icon, center - .052f, .237f, center + .052f, .435f);
            MobileTheme.Bounds(number.transform, center - .075f, .035f, center + .075f, .245f);
            MobilePopupLayout.FitText(number, 14 * unit, 11 * unit);
            number.color = TaskUIBuilder.Ink;
            number.alignment = TextAlignmentOptions.Center;
        }
    }
    private bool saving;
    private bool retryClaim;
    private DailyRewardGoal DisplayGoal => goal == DailyRewardGoal.ThreeQuests ? service.CurrentTaskGoal : goal;
    private void OnEnable()
    {
        service = GameDataManager.EnsureInstance().Service;
        if (goal == DailyRewardGoal.ThreeQuests) taskHeading = transform.Find("Text_Info")?.GetComponent<TMP_Text>();
        service.Changed += Refresh;
        claim.onClick.AddListener(Claim);
        Refresh();
    }
    private void OnDisable()
    {
        if (service != null) service.Changed -= Refresh;
        claim.onClick.RemoveListener(Claim);
    }
    private async void Claim()
    {
        if(saving || !service.IsReady)return;
        saving=true;claim.interactable=false;
        if (phoneLayout) claimLabel.text = "Saving...";
        var flights = MobileRewardFlights();
        if (flights) flights.SetRewardOrigin((RectTransform)claim.transform);
        bool saved;
        try { saved = (await service.ClaimDailyGoalAsync(DisplayGoal)).Succeeded; }
        finally
        {
            saving = false;
            if (flights) flights.SetRewardOrigin(null);
        }
        if (!this || !isActiveAndEnabled) return;
        retryClaim = !saved;
        feedback.text = phoneLayout ? "" : saved ? "Reward claimed!" : "Save failed. Retry.";
        if (!saved) Debug.LogWarning(service.LastError);
        else if (flights && !UiMotion.Reduced) flights.WatchMobileClaim();
        Refresh();
    }

    private RewardFlightUI MobileRewardFlights()
    {
        if (!phoneLayout || !MobileMainNavigation.UseAdaptiveLayout || UiMotion.Reduced) return null;
        var canvas = GetComponentInParent<Canvas>().rootCanvas;
        var mobile = canvas.GetComponentInChildren<MobileMainNavigation>();
        return mobile && mobile.IsCompact ? canvas.GetComponentInChildren<RewardFlightUI>() : null;
    }
    private void Refresh()
    {
        var displayed = DisplayGoal;
        int target = TaskService.DailyGoalTarget(displayed);
        int value = service.DailyGoalProgress(displayed);
        bool claimed = service.DailyGoalClaimed(displayed);
        var reward=service.PreviewDailyGoal(displayed);
        if (taskHeading)
            taskHeading.text = displayed == DailyRewardGoal.FirstQuest ? "Complete 1 task" : "Complete 3 tasks";
        if(experienceReward) experienceReward.text=reward.experience.ToString();
        if(fishReward) fishReward.text=reward.fishCoins.ToString();
        if (ticketReward)
        {
            bool hasTickets = reward.tickets > 0;
            if (hasTickets) ticketReward.text = reward.tickets.ToString();
            ticketReward.transform.parent.gameObject.SetActive(hasTickets);
        }
        progress.text = $"{value} / {target}" + (goal == DailyRewardGoal.Focus25Minutes ? " min" : "");
        progressBar.maxValue = target;
        progressBar.SetValueWithoutNotify(claimed ? target : value);
        claimLabel.text = claimed ? "Claimed" : value >= target ? "Claim" : "In Progress";
        claim.interactable = !saving && service.IsReady && !claimed && value >= target;
        bool ready = value >= target;
        if (inProgress)
        {
            claim.gameObject.SetActive(ready && !claimed);
            inProgress.SetActive(!ready || claimed);
            inProgressLabel.text = claimed ? "Claimed" : "In Progress";
        }
        if (rowBackground)
        {
            if (phoneLayout)
                rowBackground.color = ready && !claimed ? new Color32(209, 249, 239, 255) : MobileTheme.Mist;
            else
            {
                rowBackground.sprite = ready || claimed ? completedSprite : inProgressSprite;
                rowBackground.color = ready || claimed ? new Color32(222, 240, 255, 255) : Color.white;
            }
        }
        if (progressFill)
        {
            progressFill.sprite = ready || claimed ? completedFillSprite : inProgressFillSprite;
            progressFill.color = Color.white;
        }
        progress.color = phoneLayout ? MobileTheme.Navy : new Color32(65, 154, 239, 255);
        if (phoneLayout && ready && !claimed && retryClaim) claimLabel.text = "Retry claim";
        if (claimed) feedback.text = "";
        else if (feedback.text == "Reward claimed!") feedback.text = "";
    }
}
