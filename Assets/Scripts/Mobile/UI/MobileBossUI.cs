using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Mobile-only additions. The arena, stage controls and battle prompts stay owned by BossPageUI.
public sealed partial class MobileBossUI : MonoBehaviour
{
    [Serializable]
    public sealed class Reward
    {
        public Image tile, icon, marker, stateIcon;
        public TMP_Text threshold, caption;
        public TMP_Text effect, state;
        public Button claim;
    }

    public RectTransform hud, card, rewards, tabs;
    public Button back, tickets, select, dismiss;
    public TMP_Text balance, stageName, catValue, gearTitle, wins, hint, selection, receiptTitle, receiptDetail;
    public Image chest, cost, receiptIcon, progress;
    public GameObject badge, receipt;
    public GameObject[] alerts, selectedMarks;
    public Reward[] items;
    public Sprite check, padlock;
    public TaskDialogKeyboard pickerKeys, receiptKeys;
    public RectTransform RewardArea => rewards;

    BossPageUI page;
    MainMenuNavigation navigation;
    SqlitePlayerService service;
    LootArt art;
    int preview, currentMaster;
    bool saving;
    readonly System.Collections.Generic.List<Button> focus = new();

    public void Bind(BossPageUI owner, SqlitePlayerService player)
    {
        page = owner;
        service = player;
        navigation = page.GetComponentInParent<MainMenuNavigation>();
        art = page.GetComponent<EquipmentPageUI>().lootArt;
        back.onClick.AddListener(Back);
        tickets.onClick.AddListener(() => navigation.OpenBossTickets(tickets));
        dismiss.onClick.AddListener(CloseReceipt);
        select.onClick.AddListener(Select);
        for (int i = 0; i < items.Length; i++)
        {
            int index = i;
            items[i].claim.onClick.AddListener(() => Claim(index));
        }
        Mount();
    }

    public void Refresh(int master, bool busy, bool retry)
    {
        currentMaster = master;
        bool fighting = page.IsBattling;
        bool idle = !busy && !fighting && !retry;
        back.gameObject.SetActive(idle || fighting);
        tickets.gameObject.SetActive(idle);
        balance.text = service.Tickets.ToString();
        page.stageButton.gameObject.SetActive(idle);
        page.action.gameObject.SetActive(idle || retry);
        cost.gameObject.SetActive(idle && page.arena.IsReady);
        MobileTheme.Bounds(page.actionLabel.transform, .04f, .04f, cost.gameObject.activeSelf ? .78f : .96f, .96f);
        stageName.text = master > 0 ? $"MASTER {master}" : $"STAGE {page.SelectedBoss}";
        page.bossTitle.text = EquipmentRules.BossName(page.SelectedBoss);
        int count = 0;
        for (int i = 0; i < alerts.Length; i++)
        {
            bool pending = service.EquipmentUnlocked && service.BossMastery(i + 1).pendingClaims > 0;
            alerts[i].SetActive(pending);
            if (pending) count++;
        }
        badge.SetActive(count > 0);
        chest.sprite = count > 0 ? page.masteryChestOpen : page.masteryChestClosed;
        if (page.stagePicker.activeSelf) RefreshSelection();
        if (service.Tickets > 0 && page.message.text == "Complete a task or use Focus to earn a ticket.")
            page.message.text = "";
    }

    void Back()
    {
        if (page.stagePicker.activeSelf || page.confirmation.activeSelf || saving) return;
        if (page.IsBattling) page.Action();
        else navigation.LeaveMobileBoss();
    }

    public void Open(int id)
    {
        preview = id;
        pickerKeys.enabled = true;
        receipt.SetActive(false);
        page.stagePicker.SetActive(true);
        RefreshSelection();
        FocusPicker();
    }

    public void Preview(int id)
    {
        if (saving || receipt.activeSelf || !page.stagePicker.activeSelf) return;
        preview = id;
        RefreshSelection();
        FocusPicker();
    }

    void Select()
    {
        if (!saving && !receipt.activeSelf && service.BossUnlockError(preview) == null)
            page.SelectStage(preview);
    }

    void FocusPicker()
    {
        if (!page.stagePicker.activeInHierarchy || receipt.activeSelf) return;
        focus.Clear();
        focus.Add(page.closeStages);
        focus.AddRange(page.stageChoices);
        if (page.masterChoice.interactable) focus.Add(page.masterChoice);
        foreach (var item in items) if (item.claim.isActiveAndEnabled && item.claim.interactable) focus.Add(item.claim);
        if (select.interactable) focus.Add(select);
        pickerKeys.Open(focus.ToArray(), () => page.stagePicker.SetActive(false), false);
    }

    void RefreshSelection()
    {
        if (preview < 1 || preview > 3) preview = page.SelectedBoss;
        for (int i = 0; i < page.stageChoices.Length; i++)
        {
            var choice = page.stageChoices[i];
            bool selected = preview == i + 1;
            // Locked portraits can be inspected. Only the separate Select button enters a stage.
            choice.interactable = !saving;
            selectedMarks[i].SetActive(selected);
            portraits[i].color = selected ? MobileTheme.Action : Color.white;
            var label = page.stageCaptions[i];
            label.text = $"<size=73%>STAGE {i + 1}</size>\n{EquipmentRules.BossName(i + 1)}";
            label.color = selected ? TaskUIBuilder.Blue : MobileTheme.Muted;
        }
        var mastery = service.BossMastery(preview);
        string gate = service.BossUnlockError(preview);
        string name = EquipmentRules.BossName(preview);
        gearTitle.text = name + " gear";
        wins.text = mastery.wins == 1 ? "1 win" : $"{mastery.wins} wins";
        selection.text = gate != null ? "Locked" :
            currentMaster == 0 && preview == page.SelectedBoss ? $"Back to Stage {preview}" : $"Select Stage {preview}";
        select.interactable = gate == null && !saving;
        // Match the three marker centres (5, 10 and 15), including partial progress.
        float first = 0.2f;
        float fill = mastery.wins < 5 ? first * mastery.wins / 5f
            : Mathf.Lerp(first, 1, (mastery.wins - 5) / 10f);
        MobileTheme.Bounds(progress.transform, 0, 0, fill, 1);
        progress.enabled = mastery.wins > 0;
        int ready = 0;
        string next = "Set complete!";
        for (int i = 2; i >= 0; i--)
        {
            var item = items[i];
            var def = EquipmentRules.Catalog[(preview - 1) * 3 + i];
            int left = (i + 1) * 5 - mastery.wins;
            bool owned = service.OwnsEquipment(def.Id);
            bool available = !owned && gate == null && service.ClaimEquipmentError(def.Id) == null;
            if (available) ready++;
            if (left > 0) next = $"{left} more {(left == 1 ? "win" : "wins")} for {EquipmentRules.SlotName(def.Slot).ToLowerInvariant()}.";
            item.icon.sprite = art.Icon(def.Id);
            item.effect.text = EquipmentRules.Effect(def, 1);
            item.claim.gameObject.SetActive(available);
            item.claim.interactable = !saving;
            item.state.gameObject.SetActive(!available);
            item.stateIcon.gameObject.SetActive(!available);
            item.stateIcon.sprite = owned ? check : padlock;
            item.state.text = owned ? "Owned" : left > 0 ? $"{left} to go" : "Locked";
            item.state.color = owned ? new Color32(0, 119, 86, 255) : MobileTheme.Muted;
            item.marker.color = available ? Gold : owned ? MobileTheme.Action : MobileTheme.Sky;
            item.tile.color = available ? new Color32(255, 243, 206, 255) : MobileTheme.Mist;
            item.tile.GetComponent<Outline>().effectColor = available ? Gold : new Color32(208, 228, 246, 255);
        }
        if (gate != null && preview > 1 && service.BossMastery(preview - 1).wins == 0)
            gate = $"Defeat {EquipmentRules.BossName(preview - 1)} to unlock {name}.";
        hint.text = gate ?? (!service.EquipmentUnlocked ? "Claim a Daily Reward to unlock gear." :
            saving ? "Saving…" : ready > 0 ? "Tap Claim to collect your gear!" : next);
        page.masterDescription.text = page.masterChoice.interactable
            ? EquipmentRules.BossName(1 + (service.MasterStage - 1) % 3) + "  >" : "Defeat Demon to unlock";
    }

    static readonly Color Gold = new Color32(255, 187, 38, 255);

    async void Claim(int slot)
    {
        if (!page.stagePicker.activeInHierarchy || saving || receipt.activeSelf || !items[slot].claim.IsInteractable() || !items[slot].claim.isActiveAndEnabled) return;
        var def = EquipmentRules.Catalog[(preview - 1) * 3 + slot];
        if (service.ClaimEquipmentError(def.Id) != null) return;
        saving = true;
        RefreshSelection();
        OperationResult<bool> result;
        try { result = await service.ClaimEquipmentAsync(def.Id); }
        finally { saving = false; }
        if (!this || !isActiveAndEnabled || !page.stagePicker.activeInHierarchy || preview != def.Tier) return;
        RefreshSelection();
        if (!result.Succeeded)
        {
            hint.text = "Could not save. Tap Claim to retry.";
            FocusPicker();
            return;
        }
        receiptTitle.text = def.Name;
        receiptDetail.text = "Lv. 1   ·   " + EquipmentRules.Effect(def, 1);
        receiptIcon.sprite = art.Icon(def.Id);
        pickerKeys.enabled = false;
        receipt.SetActive(true);
        receiptKeys.Open(new[] { dismiss }, CloseReceipt);
    }

    void CloseReceipt()
    {
        receipt.SetActive(false);
        pickerKeys.enabled = true;
        FocusPicker();
    }
}
