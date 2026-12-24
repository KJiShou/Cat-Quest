using System;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(TaskDialogKeyboard))]
public sealed class EquipmentBulkUpgradeUI : MonoBehaviour
{
    [SerializeField] RectTransform card;
    [SerializeField] TMP_Text itemName, fromLevel, toLevel, statName, statChange, quantity, price, status;
    [SerializeField] Image itemIcon, itemFrame, statIcon;
    [SerializeField] Button decrease, increase, cancel, close, confirm;
    [SerializeField] Slider slider;

    TaskDialogKeyboard keyboard;
    SqlitePlayerService service;
    EquipmentDefinition item;
    Action<bool> closed;
    string requestId;
    int originalLevel, targetLevel;
    bool saving, purchased;

    void Awake()
    {
        keyboard = GetComponent<TaskDialogKeyboard>();
        slider.onValueChanged.AddListener(value => SelectLevel(originalLevel + Mathf.RoundToInt(value)));
        decrease.onClick.AddListener(() => SelectLevel(targetLevel - 1));
        increase.onClick.AddListener(() => SelectLevel(targetLevel + 1));
        cancel.onClick.AddListener(Dismiss);
        close.onClick.AddListener(Dismiss);
        confirm.onClick.AddListener(Confirm);
    }

    public bool Open(SqlitePlayerService player, EquipmentDefinition definition, int level, Sprite icon, Sprite attributeIcon, Action<bool> onClosed)
    {
        if (gameObject.activeSelf || saving || player.MaxEquipmentUpgradeLevel(definition.Id, level) <= level) return false;

        service = player;
        item = definition;
        closed = onClosed;
        originalLevel = level;
        targetLevel = level + 1;
        requestId = Guid.NewGuid().ToString("N");
        itemName.text = definition.Name;
        itemIcon.sprite = icon;
        itemFrame.color = LootShopUI.Tint(item.Tier);
        statIcon.sprite = attributeIcon;
        statName.text = item.Slot == EquipmentSlot.Weapon ? "ATK" : item.Slot == EquipmentSlot.Body ? "DEF" : "ASPD";
        gameObject.SetActive(true);
        Refresh();
        return true;
    }

    void OnEnable()
    {
        if (MobileMainNavigation.UseAdaptiveLayout) LayoutPhone();
        else OnRectTransformDimensionsChange();
    }

    void LayoutPhone()
    {
        // Retain the real upgrade slider and price label. The phone layout
        // makes the result, quantity and cost visible together.
        card.sizeDelta = new Vector2(900, 900);
        MobileTheme.Surface(card.GetComponent<Image>(), 78, Color.white);
        card.Find("TopFrame01").gameObject.SetActive(false);
        var header = card.Find("TopFrame02");
        MobilePopupLayout.Place(header, 28, 20, 844, 124);
        MobileTheme.Pill(header.GetComponent<Image>(), 124, Color.clear);
        MobilePopupLayout.Place(header.Find("Icon_PopupTitle"), 4, 14, 92, 92);
        MobilePopupLayout.Place(header.Find("Text_Title"), 106, 4, 602, 116);
        MobilePopupLayout.FitText(header.Find("Text_Title").GetComponent<TMP_Text>(), 56, 44);
        MobilePopupLayout.Place(close.transform, 730, 4, 112, 112);
        MobileTheme.Circle(close.image, MobileTheme.Mist);
        MobilePopupLayout.Place(close.transform.Find("Icon_Close"), 34, 34, 44, 44);

        MobilePopupLayout.Place(itemFrame.transform, 44, 182, 218, 218);
        MobilePopupLayout.Place(itemIcon.transform, 18, 18, 182, 182);
        MobilePopupLayout.Place(itemName.transform, 256, -38, 548, 68);
        itemName.alignment = TextAlignmentOptions.MidlineLeft;
        MobilePopupLayout.FitText(itemName, 51, 34);
        var stat = statName.transform.parent;
        var level = fromLevel.transform.parent;
        MobilePopupLayout.Place(stat, 292, 222, 566, 97);
        MobilePopupLayout.Place(level, 292, 333, 566, 97);
        foreach (var row in new[] { stat, level })
        {
            MobileTheme.Surface(row.GetComponent<Image>(), 32, row == stat ? MobileTheme.Mist : new Color32(212, 247, 228, 255));
            MobilePopupLayout.Place(row.Find("IconFrame"), 12, 12, 73, 73);
            MobilePopupLayout.Place(row.Find("Text"), 96, 0, 184, 97);
            MobilePopupLayout.FitText(row.Find("Text").GetComponent<TMP_Text>(), 39, 31);
        }
        MobilePopupLayout.Place(statChange.transform, 279, 0, 272, 97);
        MobilePopupLayout.FitText(statChange, 42, 28);
        MobilePopupLayout.Place(fromLevel.transform, 296, 0, 92, 97);
        MobilePopupLayout.Place(level.Find("Icon_Arrow"), 396, 34, 50, 30);
        MobilePopupLayout.Place(toLevel.transform, 454, 0, 96, 97);

        var amount = slider.transform.parent;
        MobilePopupLayout.Place(amount, 36, 474, 828, 152);
        MobileTheme.Pill(amount.GetComponent<Image>(), 152, MobileTheme.Mist);
        MobilePopupLayout.Place(amount.Find("Text_Quantity"), 26, 12, 154, 128);
        MobilePopupLayout.Place(decrease.transform, 196, 16, 120, 120);
        MobilePopupLayout.Place(increase.transform, 692, 16, 120, 120);
        MobilePopupLayout.Place(slider.transform, 325, 47, 356, 58);
        MobilePopupLayout.Place(quantity.transform, 24, -2, 308, 62);
        quantity.alignment = TextAlignmentOptions.Center;
        quantity.fontSize = 40;
        quantity.color = TaskUIBuilder.Ink;
        foreach (var step in new[] { decrease, increase })
        {
            MobileTheme.Circle(step.image, MobileTheme.Action, true);
            MobilePopupLayout.Place(step.transform.Find("Icon"), 34, step == increase ? 32 : 52, 52, step == increase ? 52 : 12);
            MobileDesignTokens.MinimumHitArea(step.image, 140, 10);
        }
        MobilePopupLayout.Place(status.transform, 34, 633, 832, 90);
        MobilePopupLayout.FitText(status, 38, 29);
        MobilePopupLayout.Place(cancel.transform, 36, 727, 352, 138);
        MobilePopupLayout.Place(confirm.transform, 412, 727, 452, 138);
        MobileTheme.Pill(cancel.image, 138, MobileTheme.Mist);
        MobileTheme.Pill(confirm.image, 138, new Color32(85, 232, 177, 255));
        MobilePopupLayout.Place(cancel.transform.Find("Text"), 10, 3, 332, 132);
        MobilePopupLayout.Place(confirm.transform.Find("FishCostIcon"), 34, 40, 62, 58);
        MobilePopupLayout.Place(price.transform, 104, 0, 322, 138);
        MobilePopupLayout.FitText(price, 43, 30);
        price.color = TaskUIBuilder.Ink;
        MobilePopupLayout.Apply(card, preferredWidth: 380);
    }

    void OnRectTransformDimensionsChange()
    {
        if (!card || MobileMainNavigation.UseAdaptiveLayout) return;
        Vector2 available = ((RectTransform)transform).rect.size - new Vector2(40, 40);
        card.localScale = Vector3.one * Mathf.Clamp(Mathf.Min(available.x / card.rect.width, available.y / (card.rect.height + 120)), 0, .72f);
    }

    void SelectLevel(int value)
    {
        if (saving || !isActiveAndEnabled) return;
        value = Mathf.Clamp(value, originalLevel + 1, Mathf.Max(originalLevel + 1, service.MaxEquipmentUpgradeLevel(item.Id, originalLevel)));
        if (value == targetLevel) return;
        targetLevel = value;
        requestId = Guid.NewGuid().ToString("N");
        Refresh();
    }

    void Refresh(string error = null)
    {
        int maximum = service.MaxEquipmentUpgradeLevel(item.Id, originalLevel);
        int maxLevels = Mathf.Max(1, maximum - originalLevel);
        if (slider.value > maxLevels) slider.SetValueWithoutNotify(maxLevels);
        slider.maxValue = maxLevels;
        slider.SetValueWithoutNotify(targetLevel - originalLevel);
        slider.interactable = !saving && maximum > originalLevel + 1;
        decrease.interactable = !saving && targetLevel > originalLevel + 1;
        increase.interactable = !saving && targetLevel < maximum;
        confirm.interactable = !saving && targetLevel <= maximum;
        cancel.interactable = close.interactable = !saving;
        fromLevel.text = originalLevel.ToString();
        toLevel.text = targetLevel.ToString();
        statChange.text = $"{EquipmentRules.Bonus(item, originalLevel):0.##} → {EquipmentRules.Bonus(item, targetLevel):0.##}";
        quantity.text = (targetLevel - originalLevel).ToString();
        long cost = EquipmentRules.UpgradeCost(originalLevel, targetLevel);
        price.text = MobileMainNavigation.UseAdaptiveLayout ? $"Upgrade  {cost}" : cost.ToString();
        status.text = error ?? "";
        if (saving) return;

        var events = EventSystem.current;
        var focus = events ? events.currentSelectedGameObject : null;
        Button[] buttons = new[] { cancel, decrease, increase, confirm, close }.Where(button => button.interactable).ToArray();
        keyboard.Open(buttons, Dismiss);
        if (focus && buttons.Any(button => button.gameObject == focus)) events.SetSelectedGameObject(focus);
        else if (focus == increase.gameObject && decrease.interactable) decrease.Select();
        else if (focus == decrease.gameObject && increase.interactable) increase.Select();
    }

    void Dismiss()
    {
        if (!saving) gameObject.SetActive(false);
    }

    async void Confirm()
    {
        if (saving || !isActiveAndEnabled || !confirm.interactable) return;
        saving = true;
        Refresh();
        var result = await service.UpgradeEquipmentAsync(item.Id, originalLevel, targetLevel, requestId);
        if (!this) return;
        saving = false;
        if (!isActiveAndEnabled) return;
        if (result.Succeeded)
        {
            purchased = true;
            gameObject.SetActive(false);
        }
        else Refresh(result.Message);
    }

    void OnDisable()
    {
        var callback = closed;
        bool success = purchased;
        closed = null;
        purchased = false;
        callback?.Invoke(success);
    }
}
