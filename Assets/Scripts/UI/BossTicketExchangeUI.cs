using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(TaskDialogKeyboard))]
public sealed class BossTicketExchangeUI : MonoBehaviour
{
    [SerializeField] RectTransform card;
    [SerializeField] TMP_Text unitPrice, balance, status, price, quantityText;
    [SerializeField] Button buy, cancel, decrease, increase, maximum;

    TaskDialogKeyboard keyboard;
    SqlitePlayerService service;
    Button opener;
    Action<int> closed;
    string previousExchangeId, requestId;
    int quantity;
    bool saving, purchased;

    void Awake()
    {
        keyboard = GetComponent<TaskDialogKeyboard>();
        buy.onClick.AddListener(Buy);
        cancel.onClick.AddListener(Dismiss);
        unitPrice.text = SqlitePlayerService.BossTicketFishCost.ToString();
        decrease.onClick.AddListener(() => SetQuantity(quantity - 1));
        increase.onClick.AddListener(() => SetQuantity(quantity + 1));
        maximum.onClick.AddListener(() => SetQuantity(service.MaxBossTicketExchange));
        if (MobileMainNavigation.UseAdaptiveLayout) LayoutPhone();
    }

    void LayoutPhone()
    {
        card.sizeDelta = new Vector2(860, 620);
        var heading = card.Find("Title").GetComponent<TMP_Text>();
        MobilePopupLayout.Place(heading.transform, 34, 20, 792, 70);
        MobileTheme.Surface(card.GetComponent<Image>(), 65, Color.white);
        MobileTheme.Circle(decrease.image, MobileTheme.Sky);
        MobileTheme.Circle(increase.image, MobileTheme.Sky);
        MobileTheme.Pill(maximum.image, 142, MobileTheme.Mist);
        MobileTheme.Pill(cancel.image, 136, MobileTheme.Mist);
        MobileTheme.Pill(buy.image, 136, MobileTheme.Action);
        MobilePopupLayout.Place(unitPrice.transform.parent, 34, 108, 374, 64);
        MobilePopupLayout.Place(balance.transform.parent, 428, 108, 398, 64);
        MobilePopupLayout.Place(balance.transform.parent.Find("BalanceLabel"), 16, 0, 142, 64);
        MobilePopupLayout.Place(balance.transform.parent.Find("BalanceFishIcon"), 174, 10, 48, 44);
        MobilePopupLayout.Place(balance.transform, 230, 0, 152, 64);
        MobilePopupLayout.Place(decrease.transform, 54, 212, 142, 142);
        MobilePopupLayout.Place(increase.transform, 444, 212, 142, 142);
        MobilePopupLayout.Place(maximum.transform, 616, 212, 190, 142);
        MobilePopupLayout.Place(decrease.transform.Find("Icon"), 45, 45, 52, 52);
        MobilePopupLayout.Place(increase.transform.Find("Icon"), 45, 45, 52, 52);
        MobilePopupLayout.Place(card.Find("QuantityTicketIcon"), 224, 256, 68, 54);
        MobilePopupLayout.Place(quantityText.transform, 294, 222, 134, 122);
        MobilePopupLayout.Place(status.transform, 30, 360, 800, 86);
        MobilePopupLayout.Place(cancel.transform, 34, 450, 352, 136);
        MobilePopupLayout.Place(buy.transform, 414, 450, 412, 136);
        MobilePopupLayout.Place(buy.transform.Find("Text_Ok"), 12, 12, 124, 112);
        MobilePopupLayout.Place(buy.transform.Find("TotalFishIcon"), 142, 40, 62, 56);
        MobilePopupLayout.Place(price.transform, 214, 12, 176, 112);
        foreach (var label in card.GetComponentsInChildren<TMP_Text>(true))
            MobilePopupLayout.FitText(label, 39, 26);
        MobilePopupLayout.FitText(heading, 50, 40);
        MobilePopupLayout.FitText(quantityText, 48, 30);
        MobilePopupLayout.FitText(status, 34, 27);
        MobilePopupLayout.Apply(card, preferredWidth: 410);
    }

    public bool Open(SqlitePlayerService player, Button source, Action<int> onClosed = null)
    {
        if (gameObject.activeSelf || saving || !player.IsReady) return false;

        service = player;
        opener = source;
        closed = onClosed;
        previousExchangeId = service.LastTicketExchangeId;
        requestId = Guid.NewGuid().ToString("N");
        quantity = 1;
        gameObject.SetActive(true);
        RefreshControls(restoreSelection: false);
        return true;
    }

    void OnRectTransformDimensionsChange()
    {
        if (!card || MobileMainNavigation.UseAdaptiveLayout) return;
        Vector2 available = ((RectTransform)transform).rect.size - new Vector2(32, 32);
        Vector2 size = card.rect.size;
        card.localScale = Vector3.one * Mathf.Clamp01(Mathf.Min(available.x / size.x, available.y / size.y));
    }

    void OnEnable()
    {
        OnRectTransformDimensionsChange();
        if (service != null) service.Changed += BalanceChanged;
    }

    void BalanceChanged()
    {
        if (!saving) RefreshControls();
    }

    void SetQuantity(int value)
    {
        if (saving) return;
        value = Mathf.Clamp(value, 1, Mathf.Max(1, service.MaxBossTicketExchange));
        if (value == quantity) return;
        quantity = value;
        requestId = Guid.NewGuid().ToString("N");
        RefreshControls();
    }

    void RefreshControls(string message = null, bool restoreSelection = true)
    {
        string error = service.BossTicketExchangeError(quantity);
        balance.text = service.FishCoins.ToString();
        status.text = message ?? error ?? "";
        quantityText.text = quantity.ToString();
        price.text = ((long)quantity * SqlitePlayerService.BossTicketFishCost).ToString();
        decrease.interactable = !saving && quantity > 1;
        increase.interactable = maximum.interactable = !saving && quantity < service.MaxBossTicketExchange;
        buy.interactable = !saving && service.IsReady && error == null;
        cancel.interactable = !saving;
        if (saving) return;

        var events = EventSystem.current;
        var selected = restoreSelection && events ? events.currentSelectedGameObject : null;
        var controls = new[] { cancel, decrease, increase, maximum, buy }.Where(button => button.interactable).ToArray();
        keyboard.Open(controls, Dismiss);
        if (selected && controls.Any(button => button.gameObject == selected)) events.SetSelectedGameObject(selected);
        else if (selected == increase.gameObject || selected == maximum.gameObject) decrease.Select();
        else if (selected == decrease.gameObject && increase.IsInteractable()) increase.Select();
    }

    void Dismiss()
    {
        if (!saving) gameObject.SetActive(false);
    }

    async void Buy()
    {
        if (saving || !isActiveAndEnabled || !buy.interactable) return;
        saving = true;
        RefreshControls();
        var result = await service.ExchangeBossTicketAsync(quantity, previousExchangeId, requestId);
        if (!this) return;

        saving = false;
        if (!isActiveAndEnabled) return;
        if (result.Succeeded)
        {
            purchased = true;
            gameObject.SetActive(false);
            return;
        }

        RefreshControls(result.Message);
    }

    void OnDisable()
    {
        var callback = closed;
        var source = opener;
        if (service != null) service.Changed -= BalanceChanged;
        closed = null;
        opener = null;
        callback?.Invoke(purchased ? quantity : 0);
        purchased = false;
        if (source && source.isActiveAndEnabled && source.IsInteractable()) source.Select();
    }
}
