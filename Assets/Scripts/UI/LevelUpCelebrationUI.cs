using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Displays committed level rewards. Closing or replaying visuals never changes player data.
public sealed class LevelUpCelebrationUI : MonoBehaviour
{
    public GameObject panel;
    public RectTransform design, badge, rays;
    public RectTransform footer, footerSource;
    public CanvasGroup fade;
    public TMP_Text level, info, fish, tickets;
    public GameObject ticketCard;
    public Button continueButton;
    public RewardFlightUI rewardFlight;
    readonly Queue<TaskService.LevelUpReward> pending = new Queue<TaskService.LevelUpReward>();
    SqlitePlayerService service;
    GameObject previousSelection;
    float elapsed;
    Vector3 badgeScale;
    Quaternion rayRotation;
    Rect fittedSafeArea;
    Vector2 fittedPanelSize;
    bool showing;
    public bool IsShowing => showing;
    public int PendingCount => pending.Count;

    void OnEnable()
    {
        badgeScale=badge.localScale; rayRotation=rays.localRotation;
        service=GameDataManager.EnsureInstance().Service;
        service.LevelUp+=Enqueue;
        continueButton.onClick.AddListener(Dismiss);
        panel.SetActive(false); showing=false;
    }
    void OnDisable()
    {
        if(service!=null) service.LevelUp-=Enqueue;
        continueButton.onClick.RemoveListener(Dismiss);
        pending.Clear(); CloseVisual();
    }
    void Enqueue(TaskService.LevelUpReward reward)
    {
        pending.Enqueue(reward);
    }
    void Update()
    {
        var rect=(RectTransform)transform;
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            if (!showing && pending.Count == 0) return;
            FitPhone(rect);
        }
        else
        {
            float scale=Mathf.Min(rect.rect.width/2560f,rect.rect.height/1440f);
            design.localScale=Vector3.one*scale;
        }
        // Keep the reference's lower background aligned to the fitted content,
        // while extending it to the viewport edges independently of that content.
        if(footer && footerSource) {
            var panelRect=(RectTransform)panel.transform;
            float top=panelRect.InverseTransformPoint(footerSource.TransformPoint(new Vector3(0,footerSource.rect.yMax))).y;
            footer.sizeDelta=new Vector2(0,Mathf.Max(0,top-panelRect.rect.yMin));
        }
        if(!showing) {
            // The event already follows persistence. Reward flights must not delay it.
            if(pending.Count==0) return;
            var reward=pending.Dequeue();
            level.text=reward.toLevel.ToString();
            info.text=reward.toLevel==reward.fromLevel+1 ? "You reached a new level!" : $"Level {reward.fromLevel} → {reward.toLevel}";
            fish.text="+"+reward.fishCoins; tickets.text="+"+reward.tickets;
            ticketCard.SetActive(reward.tickets>0);
            previousSelection=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
            showing=true; elapsed=0; fade.alpha=0;
            badge.localScale=badgeScale*.82f;
            panel.SetActive(true); continueButton.interactable=false;
            // Use the panel's authored sorting order above the reward flights.
            if (MobileMainNavigation.UseAdaptiveLayout && panel.TryGetComponent<Canvas>(out var overlay))
                overlay.overrideSorting = true;
        }
        elapsed+=Time.unscaledDeltaTime;
        bool reduced=UiMotion.Reduced;
        fade.alpha=reduced?1:Mathf.Clamp01(elapsed/.22f);
        float t=Mathf.Clamp01(elapsed/.55f)-1;
        float pop=1+2.70158f*t*t*t+1.70158f*t*t;
        badge.localScale=reduced?badgeScale:badgeScale*Mathf.LerpUnclamped(.82f,1,pop);
        rays.localRotation=reduced?rayRotation:rayRotation*Quaternion.Euler(0,0,elapsed*9);
        if((reduced||elapsed>=.55f) && !continueButton.interactable) {
            continueButton.interactable=true;
            if(EventSystem.current) EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
        }
        if(continueButton.interactable && UiInput.BackPressed) Dismiss();
        // Keep keyboard navigation inside the modal, including after background page updates.
        if(showing && continueButton.interactable && EventSystem.current) {
            var selected=EventSystem.current.currentSelectedGameObject;
            if(!selected || !selected.transform.IsChildOf(panel.transform))
                EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
        }
    }
    // The SimpleCasual artwork has wide decorative margins. Fit its central
    // badge and reward ribbon, keeping the action independent of that scale.
    void FitPhone(RectTransform rect)
    {
        var safe = Screen.safeArea;
        if (fittedSafeArea == safe && fittedPanelSize == rect.rect.size) return;
        var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, safe.min, camera, out var min)
            || !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, safe.max, camera, out var max)) return;

        float u = MobileDesignTokens.Units(rect);
        var size = max - min;
        bool stacked = size.x < size.y * 1.4f;
        float actionSpace = stacked ? 88 * u : 0;
        float scale = Mathf.Min(size.x / (stacked ? 1020 : 1740), (size.y - actionSpace) / 1400, .44f * u);
        if (scale <= 0) return;
        fittedSafeArea = safe;
        fittedPanelSize = rect.rect.size;
        design.localScale = Vector3.one * scale;
        design.anchoredPosition = (max + min) * .5f - rect.rect.center + Vector2.up * (actionSpace * .5f);

        float dp = u / scale;
        var button = (RectTransform)continueButton.transform;
        float width = stacked ? Mathf.Min(size.x - 36 * u, 340 * u) : Mathf.Min(size.x * .3f, 190 * u);
        button.anchorMin = button.anchorMax = Vector2.one * .5f;
        button.sizeDelta = new Vector2(width / scale, 52 * dp);
        button.anchoredPosition = stacked
            ? Vector2.up * ((48 * u - (size.y + actionSpace) * .5f) / scale)
            : new Vector2((size.x * .5f - width * .5f - 18 * u) / scale, -514);
        MobileTheme.TintStates(continueButton);
        MobileTheme.Pill(continueButton.image, button.rect.height, MobileTheme.Action);
        var label = continueButton.GetComponentInChildren<TMP_Text>(true);
        label.color = TaskUIBuilder.Ink;
        TaskUIBuilder.Stretch(label.rectTransform, 12 * dp, 12 * dp, 4 * dp, 4 * dp);
        MobilePopupLayout.FitText(label, 18 * dp, 15 * dp);
        MobilePopupLayout.FitText(info, Mathf.Min(64, 19 * dp), 42);
        var caption = (RectTransform)level.transform.parent.Find("Text_Level");
        caption.sizeDelta = new Vector2(236, 64);
        foreach (var amount in new[] { fish, tickets })
        {
            amount.rectTransform.sizeDelta = new Vector2(186, 59);
            MobilePopupLayout.FitText(amount, Mathf.Min(48, 15 * dp), 30);
        }
    }

    public void Dismiss()
    {
        if(!showing || !continueButton.interactable) return;
        CloseVisual();
    }
    void CloseVisual()
    {
        showing=false;
        if(panel) panel.SetActive(false);
        if(badge) badge.localScale=badgeScale;
        if(rays) rays.localRotation=rayRotation;
        if(fade) fade.alpha=1;
        if(EventSystem.current && previousSelection && previousSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(previousSelection);
        previousSelection=null;
    }
    void OnApplicationFocus(bool focused)
    {
        if(!focused && showing) {
            elapsed=Mathf.Max(elapsed,.55f); badge.localScale=badgeScale;
        }
    }
}
