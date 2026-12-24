using System;
using System.Collections;
using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[ExecuteAlways]
public sealed class EquipmentPageUI : MonoBehaviour
{
    public LootArt lootArt;
    public LootRevealEffect[] equipmentEffects;
    Sprite ItemIcon(EquipmentDefinition def) => lootArt&&lootArt.Icon(def.Id)?lootArt.Icon(def.Id):slotIcons[(int)def.Slot];
    public EquipmentItemDetailUI itemDetailPrefab;
    public EquipmentStatsUI statsPrefab;
    public EquipmentInventoryUI inventoryPrefab;
    public EquipmentClaimUI claimView;
    public Sprite[] emptySlotIcons;
    [SerializeField] EquipmentInventoryUI inventory;
    [SerializeField] EquipmentItemDetailUI itemDetail;
    public bool claimsOnly; public Texture2D[] gradeSheets; public Sprite catPoster; public Sprite[] statIcons; public Sprite[] tabIcons; public Sprite tabFocus;
    public TMP_FontAsset font; public Sprite rounded,blueButton,redButton;public Sprite[] slotIcons;public GameObject catPrefab;public MainMenuNavigation navigation;
    SqlitePlayerService service;[SerializeField] TMP_Text title,notice,sets,modalTitle,modalInfo,confirmInfo;
    [SerializeField] RectTransform backpack,modal,confirmation,choices,gear;[SerializeField] Button[] slots=new Button[3];[SerializeField] Image[] slotImages=new Image[3];
    [SerializeField] Button[] filters=new Button[4]; int filter;
    EquipmentHoverTarget hoverSource;
    readonly Dictionary<string, EquipmentInventoryItemUI> inventoryCells = new Dictionary<string, EquipmentInventoryItemUI>();
    readonly List<GameObject> emptyCells = new List<GameObject>();
    bool inventoryInitialized;
    readonly Image[] slotBackgrounds = new Image[3];
    readonly Color[] slotColors = new Color[3];
    Coroutine selectionFeedback;
    TaskDialogKeyboard modalKeyboard;
    Transform keyboardModal;
    int keyboardControls = -1;
    Button[] detailActions, claimActions, confirmationActions;
    GameObject confirmationReturnFocus;
    string selected;int expectedLevel;Action confirmAction;
    public bool Ready=>service!=null;public string SelectedItem=>selected;
    public RectTransform TutorialSlots => gear;
    public RectTransform TutorialBackpack => backpack;
    public RectTransform TutorialFilters => filters[0].transform.parent as RectTransform;
    public RectTransform TutorialAutoSelect => inventory.autoSelect.transform as RectTransform;
    static Color Pale=>new Color32(239,248,255,255);
    void Awake()
    {
        if(!Application.IsPlaying(gameObject))return;
        service=GameDataManager.EnsureInstance().Service;
        BindControls();
    }
    void BindControls()
    {
        var claimClose=modal.Find("Card/Close").GetComponent<Button>();
        var confirmButton=confirmation.Find("Card/Confirm").GetComponent<Button>();
        var cancelButton=confirmation.Find("Card/Cancel").GetComponent<Button>();
        detailActions=new[]{itemDetail.equip,itemDetail.upgrade,itemDetail.close};
        claimActions=new[]{claimClose}.Concat(claimView.buttons).ToArray();
        confirmationActions=new[]{cancelButton,confirmButton};
        itemDetail.Closed+=DetailClosed;
        for(int i=0;i<claimView.buttons.Length;i++){int slot=i;claimView.buttons[i].onClick.AddListener(()=>ClaimMilestone(slot));}
        claimClose.onClick.AddListener(CloseClaim);
        confirmButton.onClick.AddListener(()=>{if(confirmation.gameObject.activeInHierarchy)confirmAction?.Invoke();});
        cancelButton.onClick.AddListener(CloseConfirmation);
        itemDetail.close.onClick.AddListener(()=>itemDetail.gameObject.SetActive(false));
        itemDetail.equip.onClick.AddListener(()=>{if(service.OwnsEquipment(selected))ToggleEquip();else ConfirmClaim();});
        itemDetail.upgrade.onClick.AddListener(Upgrade);
        itemDetail.gameObject.SetActive(false);modal.gameObject.SetActive(false);confirmation.gameObject.SetActive(false);
        if(claimsOnly)return;
        for(int i=0;i<slots.Length;i++){int index=i;slotBackgrounds[i]=slots[i].GetComponent<Image>();slots[i].onClick.AddListener(()=>OpenSlot((EquipmentSlot)index));}
        for(int i=0;i<filters.Length;i++){int index=i;filters[i].onClick.AddListener(()=>{filter=index;Refresh();});}
        inventory.autoSelect.onClick.AddListener(AutoSelect);
        if(inventory.emptyAction)inventory.emptyAction.onClick.AddListener(OpenEmptyAction);
    }
    void OnEnable(){if(Ready){service.RecordsChanged+=RefreshRecords;Refresh();}}
    void OnDisable(){if(!Application.IsPlaying(gameObject))return;StopModalKeyboard();HideHover();StopSelectionFeedback();ClearAutoSelectFeedback();if(Ready)service.RecordsChanged-=RefreshRecords;ClearConfirmation();if(itemDetail)itemDetail.gameObject.SetActive(false);if(modal)modal.gameObject.SetActive(false);}
    void OnDestroy(){if(itemDetail)itemDetail.Closed-=DetailClosed;}
    static Color Grade(int tier)=>tier==1?new Color32(67,184,255,255):tier==2?new Color32(182,112,245,255):new Color32(255,201,65,255);
    void LateUpdate(){
        if(gear){float side=Mathf.Max(0,Mathf.Min((gear.rect.width-32)/3,gear.rect.height));for(int i=0;i<3;i++)Square((RectTransform)slots[i].transform,new Vector2(.5f,.5f),side,new Vector2((i-1)*(side+16),0));}
    }
    static void Square(RectTransform rect,Vector2 center,float side,Vector2 offset){
        rect.anchorMin=rect.anchorMax=center;rect.pivot=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(side,side);rect.anchoredPosition=offset;
    }
    void RefreshRecords(System.Collections.Generic.IReadOnlyCollection<PlayerRecordKind> kinds){
        if(kinds==null||kinds.Contains(PlayerRecordKind.Profile)||kinds.Contains(PlayerRecordKind.Equipment)||kinds.Contains(PlayerRecordKind.BossProgress)||kinds.Contains(PlayerRecordKind.Battles))Refresh();
    }
    public void Refresh(){
        if(!Ready||claimsOnly)return;HideHover();StopSelectionFeedback();ClearAutoSelectFeedback();inventory.HideAutoSelectRule(null);var d=service.EquipmentSnapshot;var s=service.EquipmentStats;TaskService.CatLevel(d.experience,out int level,out _,out _);title.text=MobileMainNavigation.UseAdaptiveLayout
            ? $"Cat Home  <size=75%>Lv. {level}</size>" : $"Cat Home  <size=20>Lv. {level}</size>";
        notice.text="";
        inventory.autoSelect.interactable=d.equipmentUnlocked&&d.equipment.Count>0&&!service.HasActiveBattle;
        if(service.HasActiveBattle)notice.text="Finish the current battle before changing equipment.";
        for(int i=0;i<3;i++){var id=EquipmentRules.Equipped(d,(EquipmentSlot)i);var item=d.equipment.FirstOrDefault(x=>x.id==id);slotImages[i].sprite=item==null?emptySlotIcons[i]:ItemIcon(EquipmentRules.Find(id));slotImages[i].color=item==null?new Color32(161,172,198,255):Color.white;slotColors[i]=item==null?Pale:Color.Lerp(Grade(EquipmentRules.Find(id).Tier),Color.white,.75f);slotBackgrounds[i].color=slotColors[i];}
        for(int i=0;i<3;i++)if(equipmentEffects!=null&&i<equipmentEffects.Length&&equipmentEffects[i]){
            var id=EquipmentRules.Equipped(d,(EquipmentSlot)i);
            if(service.OwnsEquipment(id)&&EquipmentRules.Find(id)?.Tier==3)equipmentEffects[i].Play();else equipmentEffects[i].Stop();
        }
        sets.text=string.Join("  ",Enumerable.Range(1,3).Where(t=>s.SetPieces[t-1]>0).Select(t=>$"{EquipmentRules.BossName(t)} {s.SetPieces[t-1]}/3"));
        for (int i = 0; i < filters.Length; i++)
        {
            bool active = filter == i;
            bool phone = MobileMainNavigation.UseAdaptiveLayout && filters[i].image;
            inventory.filterFocus[i].SetActive(!phone && active);
            if (phone)
            {
                MobileTheme.Pill(filters[i].image, 42 * MobileDesignTokens.Units(filters[i].transform),
                    active ? MobileTheme.Navy : Color.clear);
                inventory.filterIcons[i].color = active ? Color.white : MobileTheme.Muted;
            }
            else inventory.filterIcons[i].color = active ? new Color32(88,121,255,255) : new Color32(193,201,208,255);
        }
        if (!inventoryInitialized) { TaskUIBuilder.Clear(backpack); inventoryInitialized=true; }
        foreach(var existing in inventoryCells)
            if(!service.OwnsEquipment(existing.Key) || !MatchesFilter(existing.Key))
                existing.Value.gameObject.SetActive(false);
        var items=d.equipment.Where(x=>MatchesFilter(x.id)).OrderBy(x=>EquipmentRules.Find(x.id).Tier).ThenBy(x=>EquipmentRules.Find(x.id).Slot).ToArray();
        UpdateEmptyState(d,items.Length==0);
        inventory.SetVisibleItemCount(items.Length);
        notice.gameObject.SetActive(!string.IsNullOrEmpty(notice.text));
        int position=0;
        foreach(var item in items){
            var def=EquipmentRules.Find(item.id);string id=item.id;
            if (!inventoryCells.TryGetValue(id, out var cell)) {
                cell=Instantiate(inventory.itemTemplate,backpack); cell.name="Item_"+id;
                cell.button.onClick.AddListener(()=>OpenItem(id)); cell.GetComponent<EquipmentHoverTarget>().Bind(this,id);
                inventoryCells.Add(id,cell);
            }
            cell.transform.SetSiblingIndex(position++);
            cell.background.sprite=inventory.tierBackgrounds[def.Tier-1];cell.icon.sprite=ItemIcon(def);
            cell.level.text=item.level.ToString();cell.equipped.SetActive(EquipmentRules.Equipped(d,def.Slot)==id);
            if(cell.upgradeAvailable)cell.upgradeAvailable.SetActive(service.UpgradeEquipmentError(id,item.level)==null);
            cell.gameObject.SetActive(true);
            if(cell.legendaryEffect){
                if(def.Tier==3)cell.legendaryEffect.Play();
                else cell.legendaryEffect.Stop();
            }
        }
        RefreshEmptySlots();
    }
    internal void RefreshEmptySlots()
    {
        int position = inventory.VisibleItemCount;
        int emptyCount = position == 0 ? 0 : inventory.Columns * inventory.Rows - position;
        while (emptyCells.Count < emptyCount) {
            var cell=Instantiate(inventory.emptyTemplate,backpack); cell.name="EmptySlot"; emptyCells.Add(cell);
            if (MobileMainNavigation.UseAdaptiveLayout)
                MobileTheme.Surface(cell.GetComponent<Image>(), 16 * MobileDesignTokens.Units(backpack), MobileTheme.Mist);
        }
        for(int i=0;i<emptyCells.Count;i++){
            bool show=i<emptyCount;
            emptyCells[i].SetActive(show); if(show) emptyCells[i].transform.SetSiblingIndex(position++);
        }
    }
    bool MatchesFilter(string id)
    {
        var slot=EquipmentRules.Find(id).Slot;
        return filter==0 || (filter==1 && slot==EquipmentSlot.Head) || (filter==2 && slot==EquipmentSlot.Weapon) || (filter==3 && slot==EquipmentSlot.Body);
    }
    public void OpenSlot(EquipmentSlot slot){var id=service.EquippedItem(slot);if(!string.IsNullOrEmpty(id))OpenItem(id);else {notice.text="Select an owned "+EquipmentRules.SlotName(slot)+" in the Backpack.";notice.gameObject.SetActive(true);}}
    public void OpenClaim(int boss){
        if (claimsOnly && TryGetComponent<BossPageUI>(out var page) && page.Mobile)
        {
            page.ShowMobileGear(boss);
            return;
        }
        if(!Ready)return;ClearConfirmation();HideHover();itemDetail.gameObject.SetActive(false);modal.gameObject.SetActive(true);modal.SetAsLastSibling();choices.gameObject.SetActive(true);modalInfo.text="";modalTitle.text=EquipmentRules.BossName(boss)+" Set";
        claimView.Show(service.EquipmentSnapshot,boss,service.EquipmentUnlocked);
        for(int i=0;i<claimView.buttons.Length;i++){var def=EquipmentRules.Catalog.Single(x=>x.Tier==boss&&(int)x.Slot==i);claimView.itemIcons[i].sprite=ItemIcon(def);claimView.buttons[i].GetComponent<EquipmentHoverTarget>().Bind(this,def.Id);}
        RefreshModalKeyboard(true);
    }
    public void ShowHover(EquipmentHoverTarget source,string id,Vector2 position)
    {
        bool reward=source&&source.masteryReward&&source.transform.IsChildOf(claimView.transform)&&modal.gameObject.activeSelf;
        if(!Ready||(!reward&&(claimsOnly||modal.gameObject.activeSelf))||!isActiveAndEnabled||confirmation.gameObject.activeSelf||
            (itemDetail.gameObject.activeSelf&&!itemDetail.IsHoverPreview))return;
        if(string.IsNullOrEmpty(id)||(!reward&&!service.OwnsEquipment(id))){HideHover();return;}
        hoverSource=source;ShowItem(id,true,position);
    }
    public void MoveHover(EquipmentHoverTarget source,Vector2 position)
    {
        if(hoverSource==source&&itemDetail.IsHoverPreview)itemDetail.MoveHoverPreview(position);
    }
    public void HideHover(EquipmentHoverTarget source=null)
    {
        if(source&&source!=hoverSource)return;
        hoverSource=null;
        if(itemDetail&&itemDetail.IsHoverPreview)itemDetail.gameObject.SetActive(false);
    }
    void OnApplicationFocus(bool focused){if(!focused){HideHover();StopSelectionFeedback();ClearAutoSelectFeedback();if(inventory)inventory.HideAutoSelectRule(null);}}
    void Update(){
        if(!Application.IsPlaying(gameObject)||!Ready)return;
        RefreshModalKeyboard();
        if(!keyboardModal&&hoverSource&&UnityEngine.InputSystem.Keyboard.current!=null&&UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)HideHover();
    }
    public void OpenItem(string id){ClearConfirmation();HideHover();ShowItem(id,false,Vector2.zero);}
    void ShowItem(string id,bool hover,Vector2 position){
        var def=EquipmentRules.Find(id);if(def==null)return;
        var d=service.EquipmentSnapshot;var item=d.equipment.FirstOrDefault(x=>x.id==id);
        bool owned=item!=null;int itemLevel=item?.level??1;
        if(!hover){selected=id;expectedLevel=itemLevel;}
        itemDetail.SetHoverPreview(hover, position, def.IsLoot && (int)EquipmentRules.Ability(def) == 0);
        if(!hover)modal.gameObject.SetActive(false);itemDetail.gameObject.SetActive(true);itemDetail.transform.SetAsLastSibling();
        itemDetail.itemName.text=def.Name;itemDetail.tier.text=def.IsLoot?LootRules.Rarity(def.Tier):EquipmentRules.BossName(def.Tier).ToUpperInvariant()+" SET";
        itemDetail.level.text=itemLevel.ToString();itemDetail.itemIcon.sprite=ItemIcon(def);
        itemDetail.currentLabel.text=def.Slot==EquipmentSlot.Weapon?"Attack":def.Slot==EquipmentSlot.Body?"Defence":"Speed";
        itemDetail.currentValue.text=EquipmentRules.Effect(def,itemLevel);itemDetail.nextValue.text=EquipmentRules.Effect(def,itemLevel+1);
        int statIndex=def.Slot==EquipmentSlot.Weapon?1:def.Slot==EquipmentSlot.Body?2:3;
        if(statIcons!=null&&statIcons.Length>statIndex){itemDetail.currentIcon.sprite=statIcons[statIndex];itemDetail.nextIcon.sprite=statIcons[statIndex];}
        int set=service.EquipmentStats.SetPieces[def.Tier-1];
        itemDetail.setInfo.text=$"{EquipmentRules.BossName(def.Tier)} set";
        itemDetail.ShowSet(def.Tier,set);itemDetail.ShowAbility(def);
        foreach(var card in itemDetail.setBonusCards)card.gameObject.SetActive(!def.IsLoot);
        foreach(var pip in itemDetail.setProgressPips)pip.gameObject.SetActive(!def.IsLoot);
        if(def.IsLoot){
            itemDetail.setInfo.text="";itemDetail.setProgress.text="";
            foreach(var pip in itemDetail.setProgressPips)pip.color=new Color32(221,226,239,255);
            foreach(var value in itemDetail.setBonusValues)value.text="-";
            foreach(var label in itemDetail.setBonusTitles)label.text="NO SERIES BONUS";
            foreach(var card in itemDetail.setBonusCards)card.color=new Color32(244,244,250,255);
        }
        itemDetail.equip.gameObject.SetActive(!owned||!claimsOnly);
        bool phone = MobileMainNavigation.UseAdaptiveLayout;
        itemDetail.upgrade.gameObject.SetActive(owned && !claimsOnly);
        itemDetail.upgradeCaption.SetActive(owned && !claimsOnly && !phone);
        var cost = EquipmentRules.UpgradeCost(itemLevel);
        itemDetail.price.text = phone ? $"Upgrade  {cost}" : $"{cost} Fish";
        if(owned){
            itemDetail.equipLabel.text=EquipmentRules.Equipped(d,def.Slot)==id?"Unequip":"Equip";
            itemDetail.equip.interactable=service.EquipmentUnlocked;
            string error=service.UpgradeEquipmentError(id,itemLevel);
            itemDetail.upgrade.interactable=error==null;itemDetail.status.text=error??"";
        }else{
            itemDetail.equipLabel.text="Claim";
            itemDetail.equip.interactable=service.ClaimEquipmentError(id)==null;
            itemDetail.status.text=!service.EquipmentUnlocked?"Claim a Daily Reward to unlock equipment.":itemDetail.equip.interactable?"Uses 1 mastery reward. Starts at Lv. 1.":"No mastery rewards available.";
        }
        itemDetail.upgrade.GetComponent<EquipmentUpgradeFeedback>().SetPreview($"+{EquipmentRules.Bonus(def,itemLevel+1)-EquipmentRules.Bonus(def,itemLevel):0.##} {(def.Slot==EquipmentSlot.Weapon?"ATK":def.Slot==EquipmentSlot.Body?"DEF":"ASPD")}");
        itemDetail.close.gameObject.SetActive(!hover);
        float units = MobileDesignTokens.Units(itemDetail.transform);
        if (!hover && units > 0)
        {
            foreach (var label in new[] { itemDetail.itemName, itemDetail.status, itemDetail.price, itemDetail.equipLabel })
                MobileDesignTokens.MinimumFont(label, MobileDesignTokens.FontBody * units);
            foreach (var button in new[] { itemDetail.equip, itemDetail.upgrade })
            {
                MobileDesignTokens.MinimumHeight((RectTransform)button.transform, MobileDesignTokens.PrimaryButtonHeight * units);
                MobileDesignTokens.MinimumHitArea(button.targetGraphic, MobileDesignTokens.MinTouchTarget * units, 8 * units);
            }
        }
        if(hover){
            itemDetail.equip.gameObject.SetActive(false);itemDetail.upgrade.gameObject.SetActive(false);itemDetail.upgradeCaption.SetActive(false);
            itemDetail.status.text=hoverSource&&hoverSource.masteryReward?(owned?"Collected":service.ClaimEquipmentError(id)??"Ready to collect"):"";
        }else RefreshModalKeyboard(true);
    }

    async void ClaimMilestone(int slot)
    {
        if(!Ready||!claimView.buttons[slot].IsInteractable())return;
        var def=EquipmentRules.Catalog.Single(x=>x.Tier==claimView.Boss&&(int)x.Slot==slot);
        HideHover();
        bool success=(await service.ClaimEquipmentAsync(def.Id)).Succeeded;
        if (!this || !isActiveAndEnabled) return;
        claimView.Show(service.EquipmentSnapshot,claimView.Boss,service.EquipmentUnlocked);
        claimView.status.text=success?"Received "+def.Name+" - "+EquipmentRules.Effect(def,1):service.LastError;
        if(success)claimView.PlayCollected(slot);
        RefreshModalKeyboard(true);
    }

    void Ask(string text,Action action){if(confirmation.gameObject.activeSelf)return;itemDetail.upgrade.GetComponent<EquipmentUpgradeFeedback>().Dismiss();confirmationReturnFocus=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;confirmInfo.text=text;confirmAction=action;confirmation.gameObject.SetActive(true);confirmation.SetAsLastSibling();RefreshModalKeyboard(true);}
    void Result(bool success){if(success){ClearConfirmation();if(claimsOnly)OpenClaim(EquipmentRules.Find(selected).Tier);else OpenItem(selected);}else confirmInfo.text=service.LastError+"\nTry again or cancel.";}

    // One shared keyboard owner handles the top equipment surface. Underlying
    // details never process the same Escape or steal focus from a confirmation.
    void RefreshModalKeyboard(bool force=false,GameObject returnTo=null)
    {
        if(!Ready||!isActiveAndEnabled){StopModalKeyboard();return;}
        if(itemDetail.bulkUpgrade&&itemDetail.bulkUpgrade.isActiveAndEnabled){StopModalKeyboard();return;}
        Transform top=confirmation.gameObject.activeInHierarchy?confirmation
            :itemDetail.gameObject.activeInHierarchy&&!itemDetail.IsHoverPreview?itemDetail.transform
            :modal.gameObject.activeInHierarchy?modal:null;
        if(!top){StopModalKeyboard();return;}
        var candidates=top==confirmation?confirmationActions:top==modal?claimActions:detailActions;
        int available=0;
        for(int i=0;i<candidates.Length;i++)if(candidates[i]&&candidates[i].gameObject.activeInHierarchy&&candidates[i].IsInteractable())available|=1<<i;
        if(!force&&keyboardModal==top&&keyboardControls==available)return;
        var previous=returnTo?returnTo:EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
        var controls=candidates.Where((button,index)=>(available&(1<<index))!=0).ToArray();
        if(!modalKeyboard)modalKeyboard=gameObject.AddComponent<TaskDialogKeyboard>();
        modalKeyboard.enabled=true;
        keyboardModal=top;keyboardControls=available;
        modalKeyboard.Open(controls,DismissTopModal);
        if(previous&&controls.Any(button=>button.gameObject==previous)&&EventSystem.current)EventSystem.current.SetSelectedGameObject(previous);
    }
    void StopModalKeyboard(){keyboardModal=null;keyboardControls=-1;if(modalKeyboard)modalKeyboard.enabled=false;}
    void ClearConfirmation(){confirmAction=null;confirmationReturnFocus=null;if(confirmation)confirmation.gameObject.SetActive(false);}
    void CloseConfirmation(){var previous=confirmationReturnFocus;ClearConfirmation();RefreshModalKeyboard(true,previous);}
    void CloseClaim(){HideHover();modal.gameObject.SetActive(false);RefreshModalKeyboard(true);}
    void DetailClosed(){ClearConfirmation();RefreshModalKeyboard(true);}
    void DismissTopModal()
    {
        if(hoverSource){HideHover();return;}
        if(confirmation.gameObject.activeInHierarchy)CloseConfirmation();
        else if(itemDetail.gameObject.activeInHierarchy&&!itemDetail.IsHoverPreview)itemDetail.gameObject.SetActive(false);
        else if(modal.gameObject.activeInHierarchy)CloseClaim();
    }
    bool commandPending;
    async void ToggleEquip(){
        if(commandPending)return;commandPending=true;
        var def=EquipmentRules.Find(selected);string id=selected;
        bool worn=service.EquippedItem(def.Slot)==id;
        bool success;
        try{success=(worn?await service.UnequipAsync(def.Slot):await service.EquipAsync(id,def.Slot)).Succeeded;}finally{commandPending=false;}
        if (!this || !isActiveAndEnabled) return;
        if(success){
            if(def.Slot==EquipmentSlot.Weapon) PreviewWeapon(worn ? null : id);
            if (MobileMainNavigation.UseAdaptiveLayout && (!itemDetail.isActiveAndEnabled || selected != id)) return;
            Result(true);
            itemDetail.status.text=worn?"Unequipped.":"Equipped.";
        }
        else itemDetail.status.text=service.LastError;
    }
    async void AutoSelect(){
        if(commandPending)return;commandPending=true;
        StopSelectionFeedback();ClearAutoSelectFeedback();inventory.HideAutoSelectRule(null);
        var previous=service.EquipmentSnapshot;
        bool saved;try{saved=(await service.AutoEquipAsync()).Succeeded;}finally{commandPending=false;}
        if(!this || !isActiveAndEnabled)return;
        if(!saved){notice.text=service.LastError;notice.gameObject.SetActive(true);return;}
        // Feedback follows the committed loadout; the existing stat rows show its values.
        var current=service.EquipmentSnapshot;
        int mask=0;
        for(int i=0;i<3;i++)if(EquipmentRules.Equipped(previous,(EquipmentSlot)i)!=EquipmentRules.Equipped(current,(EquipmentSlot)i))mask|=1<<i;
        notice.text="";notice.gameObject.SetActive(false);
        if(inventory.autoSelectFeedback)inventory.autoSelectFeedback.SetActive(true);
        if(inventory.autoSelectPowerDelta){
            inventory.autoSelectPowerDelta.text=mask==0?"":Delta(EquipmentRules.Calculate(current).Final.Power-EquipmentRules.Calculate(previous).Final.Power);
            inventory.autoSelectPowerDelta.transform.parent.gameObject.SetActive(mask!=0);
        }
        if ((mask & (1 << (int)EquipmentSlot.Weapon)) != 0) PreviewWeapon(current.equippedWeaponId);
        if(mask!=0&&!UiMotion.Reduced)selectionFeedback=StartCoroutine(HighlightSelection(mask));
    }
    private void PreviewWeapon(string weapon)
    {
        if (!claimsOnly && MobileMainNavigation.UseAdaptiveLayout &&
            TryGetComponent<EquipmentPortraitLayout>(out var mobile))
            mobile.PreviewWeapon(weapon);
    }
    void ClearAutoSelectFeedback(){
        if(!inventory)return;
        if(inventory.autoSelectFeedback)inventory.autoSelectFeedback.SetActive(false);
        if(inventory.autoSelectPowerDelta){inventory.autoSelectPowerDelta.text="";inventory.autoSelectPowerDelta.transform.parent.gameObject.SetActive(false);}
    }
    static string Delta(double value)=>value.ToString("+0.##;-0.##;0",System.Globalization.CultureInfo.InvariantCulture);
    IEnumerator HighlightSelection(int mask)
    {
        float elapsed=0;
        while(elapsed<1.2f&&!UiMotion.Reduced){
            float amount=.6f*(1-Mathf.Clamp01(elapsed/1.2f));
            for(int i=0;i<3;i++)if((mask&(1<<i))!=0)slotBackgrounds[i].color=Color.Lerp(slotColors[i],new Color32(255,208,75,255),amount);
            elapsed+=Time.unscaledDeltaTime;yield return null;
        }
        for(int i=0;i<3;i++)slotBackgrounds[i].color=slotColors[i];
        selectionFeedback=null;
    }
    void StopSelectionFeedback()
    {
        if(selectionFeedback==null)return;
        StopCoroutine(selectionFeedback);selectionFeedback=null;
        for(int i=0;i<3;i++)if(slotBackgrounds[i])slotBackgrounds[i].color=slotColors[i];
    }
    int ReadyClaimBoss(PlayerData data)=>data.bossProgress.Where(progress=>progress.pendingClaims>0)
        .Select(progress=>progress.bossId).FirstOrDefault(boss=>EquipmentRules.Catalog.Any(def=>def.Tier==boss&&service.ClaimEquipmentError(def.Id)==null));
    void UpdateEmptyState(PlayerData data,bool empty)
    {
        if(!inventory.emptyState)return;
        inventory.emptyState.SetActive(empty);
        if(inventory.emptyMessage)inventory.emptyMessage.gameObject.SetActive(false);
        if(!empty)return;
        int icon;string threshold="",action;
        if(data.equipment.Count>0){icon=0;action="All equipment";}
        else if(!data.equipmentUnlocked){icon=1;action="Daily Rewards";}
        else if(!service.CanAccess(ProgressionFeature.Boss)){icon=2;threshold="Lv.5";action="Tasks";}
        else if(ReadyClaimBoss(data)>0){icon=3;action="Claim";}
        else{
            icon=4;action="Boss";
            int wins=data.bossProgress.FirstOrDefault(progress=>progress.bossId==1)?.wins??0;
            threshold=$"{Mathf.Clamp(wins,0,5)} / 5 wins";
        }
        if(inventory.emptyIcon&&inventory.emptyStateIcons!=null&&icon<inventory.emptyStateIcons.Length){
            inventory.emptyIcon.sprite=inventory.emptyStateIcons[icon];
            inventory.emptyIcon.color=icon==0||icon==2?TaskUIBuilder.Ink:Color.white;
        }
        inventory.emptyHeading.text=threshold;
        inventory.emptyHeading.gameObject.SetActive(!string.IsNullOrEmpty(threshold));
        inventory.emptyActionLabel.text=action;
    }
    void OpenEmptyAction()
    {
        var data=service.EquipmentSnapshot;
        if(data.equipment.Count>0){filter=0;Refresh();return;}
        if(!navigation)return;
        if (!data.equipmentUnlocked)
        {
            if (navigation.TryGetComponent<MobileMainNavigation>(out var mobile) && mobile.IsCompact)
                mobile.OpenDailyRewards();
            else navigation.ShowPage(MainMenuPage.Dashboard);
            return;
        }
        if(!service.CanAccess(ProgressionFeature.Boss)){navigation.ShowPage(MainMenuPage.Tasks);return;}
        int claim=ReadyClaimBoss(data);
        if(navigation.ShowPage(MainMenuPage.Boss)&&claim>0)navigation.pages[(int)MainMenuPage.Boss].GetComponent<EquipmentPageUI>().OpenClaim(claim);
    }
    void Upgrade(){
        if(commandPending||!itemDetail.upgrade.interactable)return;
        itemDetail.upgrade.GetComponent<EquipmentUpgradeFeedback>().Dismiss();
        string id=selected;
        var definition=EquipmentRules.Find(id);
        if(!itemDetail.bulkUpgrade.Open(service,definition,expectedLevel,ItemIcon(definition),itemDetail.currentIcon.sprite,success=>{
            if(!this||!isActiveAndEnabled||!itemDetail.gameObject.activeInHierarchy||selected!=id)return;
            if(success){Result(true);itemDetail.status.text="Upgraded.";itemDetail.upgrade.GetComponent<EquipmentUpgradeFeedback>().PlaySuccess();}
            RefreshModalKeyboard(true,itemDetail.upgrade.gameObject);
        }))return;
        StopModalKeyboard();
    }
    void ConfirmClaim(){string id=selected;Ask("Claim "+EquipmentRules.Find(id).Name+"?\nUses 1 mastery reward. Starts at Lv. 1.",async ()=>{bool saved=(await service.ClaimEquipmentAsync(id)).Succeeded;if(this&&isActiveAndEnabled&&selected==id)Result(saved);});}
}
