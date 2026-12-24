using System;
using System.Collections;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using static MobilePopupLayout;

// All surfaces/templates are authored in the project prefab. This is presentation only.
public sealed class LootShopUI : MonoBehaviour
{
    public LootArt art;
    public RectTransform panel;
    public Button close, single, ten, skip, done, confirm, cancel;
    public TMP_Text balance, status, confirmationText, resultTitle;
    public GameObject confirmation, reveal;
    public Image chest;
    public RectTransform results;
    public LootShopItemUI resultTemplate;
    public LootShopItemUI[] catalog;
    public float openingSeconds=1.8f;
    public float chestFrameScale=.65f;
    public Button information, informationClose;
    public GameObject informationPanel;
    public TMP_Text informationText;
    public TMP_Text[] rarityRates, duplicateValues;
    public TMP_Text confirmCost;
    [SerializeField] Button addTicket;
    [SerializeField] BossTicketExchangeUI ticketExchange;
    public EquipmentItemDetailUI hoverDetail;
    public Sprite[] slotIcons, statIcons;
    public Image flyingIcon;
    public float flightSeconds=.48f, tenFlightSeconds=.24f, flightGap=.035f;
    public int ChestFrameIndex {get;private set;}
    public Vector2 chestCanvasOffset=new Vector2(-470,-35);
    readonly List<LootShopItemUI> revealedItems=new List<LootShopItemUI>();
    LootShopItemUI hoverSource;
    bool? tallPanel;
    public int RevealedCount {get;private set;}
    SqlitePlayerService service;
    TaskDialogKeyboard keyboard;
    Coroutine animation;
    LootReceipt shown;
    int pendingCount;
    string requestId;
    bool busy;
    bool playRewardSound;
    public bool Revealing => animation!=null;
    void Awake(){
        service=GameDataManager.EnsureInstance().Service;
        keyboard=GetComponent<TaskDialogKeyboard>();
        close.onClick.AddListener(Close);
        single.onClick.AddListener(()=>Prepare(1));ten.onClick.AddListener(()=>Prepare(10));
        addTicket.onClick.AddListener(PrepareTicketExchange);
        confirm.onClick.AddListener(Purchase);cancel.onClick.AddListener(Cancel);
        skip.onClick.AddListener(FinishReveal);done.onClick.AddListener(CloseResults);
        information.onClick.AddListener(OpenInformation);informationClose.onClick.AddListener(CloseInformation);
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            hoverDetail.close.onClick.AddListener(() => HideHover());
            hoverDetail.Closed += CloseItem;
        }
        for(int row=0;row<3;row++){
            int tier=3-row;rarityRates[row].text=LootRules.Percent(tier)+"%";
            duplicateValues[row].text="+"+LootRules.DuplicateFish(tier);
        }
        for(int i=0;i<catalog.Length;i++){
            var def=LootRules.Catalog[i];var card=catalog[i];
            card.icon.sprite=art.Icon(def.Id);card.title.text=def.Name;
            card.Bind(this,def.Id);card.slotIcon.sprite=slotIcons[(int)def.Slot];
            card.description.text="";
        }
    }
    void OnEnable(){if(service==null)return;service.Changed+=Refresh;Refresh();FocusMain();}
    void OnDisable(){
        if(service!=null)service.Changed-=Refresh;
        HideHover();StopAnimation();confirmation.SetActive(false);reveal.SetActive(false);informationPanel.SetActive(false);busy=false;pendingCount=0;requestId=null;playRewardSound=false;
        if(keyboard)keyboard.enabled=false;
    }
    void OnApplicationFocus(bool focused){if(!focused){HideHover();if(animation!=null)FinishReveal();}}
    void LateUpdate()
    {
        if (!panel) return;
        if (MobileMainNavigation.UseAdaptiveLayout)
        {
            if (tallPanel != MobileDesignTokens.IsPortrait) LayoutShop(MobileDesignTokens.IsPortrait);
            return;
        }
        var bounds = ((RectTransform)transform).rect;
        panel.localScale = Vector3.one * Mathf.Min(1, (bounds.width - 32) / 1600, (bounds.height - 32) / 900);
    }

    void LayoutShop(bool tall)
    {
        tallPanel = tall;
        float w = tall ? 900 : 1220, h = tall ? 1060 : 640;
        panel.sizeDelta = new Vector2(w, h);
        MobileTheme.Surface(panel.GetComponent<Image>(), 72, Color.white);
        MobileTheme.Pill(close.image, 116, MobileTheme.Sky);
        MobileTheme.Circle(information.image, MobileTheme.Sky);
        MobileTheme.Circle(addTicket.image, Color.white);
        Place(addTicket.transform.Find("Icon"), 25, 25, 54, 54);
        MobileTheme.Pill(balance.transform.parent.GetComponent<Image>(), 108, MobileTheme.Mist);
        var title = panel.Find("Text").GetComponent<TMP_Text>();
        Place(title.transform, 34, 18, w - 534, 110);
        FitText(title, 48, 34);
        Place(close.transform, w - 184, 14, 164, 116);
        FitText(close.GetComponentInChildren<TMP_Text>(true), 39, 32);
        Place(balance.transform.parent, w - 484, 16, 276, 108);
        Place(balance.transform.parent.Find("Icon_Gem"), 6, 26, 70, 56);
        Place(balance.transform, 74, 8, 94, 92);
        FitText(balance, 43, 28);
        Place(addTicket.transform, 168, 2, 104, 104);
        Place(status.transform, 30, h - 98, w - 60, 90);
        FitText(status, 36, 28);
        var offer = panel.Find("ChestOffer");
        MobileTheme.Surface(offer.GetComponent<Image>(), 65, MobileTheme.Mist);
        Place(offer, 28, 154, w - 56, h - 262);
        Place(offer.Find("ChestPreview"), tall ? 174 : 68, tall ? 24 : 12, tall ? 496 : 350, tall ? 470 : 330);
        Place(information.transform, tall ? 685 : 436, 32, 118, 118);
        Place(information.transform.Find("InformationIcon"), 23, 23, 72, 72);
        LayoutCost(single, tall ? 26 : 654, tall ? 590 : 36, tall ? 380 : 458);
        LayoutCost(ten, tall ? 438 : 654, tall ? 590 : 202, tall ? 380 : 458);

        var card = confirmation.transform.Find("Card");
        MobileTheme.Surface(card.GetComponent<Image>(), 72, Color.white);
        MobileTheme.Pill(cancel.image, 148, MobileTheme.Mist);
        Place(card, (w - 832) / 2, (h - 440) / 2, 832, 440);
        Place(confirmationText.transform, 32, 42, 768, 138);
        confirmationText.alignment = TextAlignmentOptions.Center;
        FitText(confirmationText, 50, 36);
        Place(cancel.transform, 32, 248, 354, 148);
        FitText(cancel.GetComponentInChildren<TMP_Text>(true), 41, 32);
        LayoutCost(confirm, 416, 248, 384);
        LayoutCatalog(tall, w, h);
        LayoutRewards(tall, w, h);
        MobilePopupLayout.Apply(panel, preferredWidth: tall ? 410 : 580);
    }

    static void LayoutCost(Button button, float x, float y, float width)
    {
        Place(button.transform, x, y, width, 148);
        MobileTheme.Pill(button.image, 148, MobileTheme.Action);
        var label = button.transform.Find("Text_Ok").GetComponent<TMP_Text>();
        var count = button.transform.Find("TicketCount").GetComponent<TMP_Text>();
        Place(label.transform, 8, 18, width - 160, 112);
        Place(button.transform.Find("TicketIcon"), width - 150, 50, 62, 48);
        Place(count.transform, width - 80, 18, 72, 112);
        FitText(label, 40, 32);
        FitText(count, 40, 32);
    }

    void LayoutCatalog(bool tall, float w, float h)
    {
        var card = informationPanel.transform.Find("Card");
        MobileTheme.Surface(card.GetComponent<Image>(), 72, Color.white);
        MobileTheme.Pill(informationClose.image, 108, MobileTheme.Sky);
        Place(card, 0, 0, w, h);
        var heading = card.Find("Heading").GetComponent<TMP_Text>();
        Place(heading.transform, 28, 12, 390, 100);
        FitText(heading, 46, 36);
        var duplicates = card.Find("DuplicateHeading").GetComponent<TMP_Text>();
        Place(duplicates.transform, w - 466, 15, 250, 90);
        FitText(duplicates, 32, 28);
        Place(informationClose.transform, w - 186, 10, 164, 108);
        FitText(informationClose.GetComponentInChildren<TMP_Text>(true), 38, 28);
        float stride = tall ? 304 : 166;
        for (int row = 0; row < rarityRates.Length; row++)
        {
            float y = 126 + row * stride;
            var label = card.Find("RarityLabel" + (3 - row));
            Place(label, 22, y, 244, 60);
            FitText(label.GetComponentInChildren<TMP_Text>(true), 34, 27);
            Place(rarityRates[row].transform, tall ? 276 : 22, tall ? y : y + 64, 180, 62);
            FitText(rarityRates[row], 38, 30);
            Place(card.Find("DuplicateIcon" + (3 - row)), w - 224, y + (tall ? 0 : 42), 62, 58);
            Place(duplicateValues[row].transform, w - 150, y + (tall ? 0 : 42), 132, 60);
            FitText(duplicateValues[row], 38, 28);
        }
        var slots = new int[3];
        for (int i = 0; i < catalog.Length; i++)
        {
            int row = 3 - LootRules.Catalog[i].Tier;
            float x = (tall ? 20 : 276) + slots[row]++ * (tall ? 145 : 119);
            var item = catalog[i];
            float slotWidth = tall ? 135 : 109, slotHeight = tall ? 172 : 126;
            Place(item.transform, x, (tall ? 214 : 130) + row * stride, slotWidth, slotHeight);
            Place(item.icon.transform, 10, 12, slotWidth - 20, slotHeight - 40);
            item.icon.preserveAspect = true;
            Place(item.slotIcon.transform, slotWidth - 36, slotHeight - 36, 30, 30);
            if (item.ownedIcon) Place(item.ownedIcon.transform, 4, 4, 34, 34);
        }
    }

    void LayoutRewards(bool tall, float w, float h)
    {
        var popup = reveal.transform.Find("RewardReference/Popup");
        Place(popup, 16, 70, w - 32, h - 94);
        Place(popup.Find("TitleRibbon"), (w - 716) / 2, -50, 684, 114);
        Place(results, tall ? 32 : 412, tall ? 500 : 148, tall ? 836 : 774, tall ? 366 : 308);
        var grid = results.GetComponent<GridLayoutGroup>();
        grid.cellSize = tall ? new Vector2(154, 168) : new Vector2(142, 144);
        grid.spacing = new Vector2(10, 10);
        Place(resultTemplate.slotIcon.transform, tall ? 116 : 104, 6, 32, 32);
        foreach (var item in revealedItems)
            if (item) Place(item.slotIcon.transform, tall ? 116 : 104, 6, 32, 32);
        chestCanvasOffset = tall ? new Vector2(0, 220) : new Vector2(-392, 0);
        Place(skip.transform, (w - 380) / 2, h - 162, 380, 120);
        MobileTheme.Pill(skip.image, 120, MobileTheme.Sky);
        MobileTheme.Pill(done.image, 120, MobileTheme.Action);
        Place(done.transform, (w - 380) / 2, h - 162, 380, 120);
        FitText(skip.GetComponentInChildren<TMP_Text>(true), 42, 34);
        FitText(done.GetComponentInChildren<TMP_Text>(true), 42, 34);
        if (shown != null && reveal.activeSelf && chest.sprite) ApplyChestFrame(chest.sprite);
    }

    void CloseItem()
    {
        hoverSource = null;
        if (!isActiveAndEnabled) return;
        if (informationPanel.activeSelf)
            keyboard.Open(new[]{informationClose}.Concat(catalog.Select(c=>c.button)).ToArray(), CloseInformation);
        else if (reveal.activeSelf) keyboard.Open(new[] { done }.Concat(revealedItems.Select(item => item.button)).ToArray(), CloseResults);
    }
    void Refresh(){
        balance.text=service.Tickets.ToString();
        for(int i=0;i<catalog.Length;i++)catalog[i].SetOwned(service.OwnsEquipment(LootRules.Catalog[i].Id));
        single.interactable=!busy&&service.LootError(1)==null;
        ten.interactable=!busy&&service.LootError(10)==null;
        addTicket.interactable=!busy&&ticketExchange&&service.IsReady;
        if(!busy)status.text=service.LootError(1)??"";
    }
    void FocusMain(){
        keyboard.enabled=true;keyboard.Open(new[]{close,addTicket,information,single,ten}.Where(b=>b&&b.interactable).ToArray(),Close);
    }
    public void OpenInformation(){if(busy)return;HideHover();informationPanel.SetActive(true);keyboard.Open(new[]{informationClose}.Concat(catalog.Select(c=>c.button)).ToArray(),CloseInformation);}
    public void CloseInformation(){HideHover();informationPanel.SetActive(false);FocusMain();}
    public void ShowHover(LootShopItemUI source,string id,Vector2 position){
        if(!isActiveAndEnabled||(busy&&(!reveal.activeSelf||Revealing))||!source||!source.gameObject.activeInHierarchy)return;
        var def=EquipmentRules.Find(id);if(def==null)return;
        hoverSource=source;var item=service.EquipmentSnapshot.equipment.FirstOrDefault(e=>e.id==id);int level=item?.level??1;
        bool phone = MobileMainNavigation.UseAdaptiveLayout;
        hoverDetail.SetHoverPreview(!phone,position);hoverDetail.gameObject.SetActive(true);
        hoverDetail.itemName.text=def.Name;hoverDetail.itemIcon.sprite=art.Icon(id);hoverDetail.level.text=level.ToString();
        hoverDetail.ShowSet(def.Tier,0);hoverDetail.ShowAbility(def);hoverDetail.tier.text=LootRules.Rarity(def.Tier);
        hoverDetail.currentLabel.text=def.Slot==EquipmentSlot.Weapon?"Attack":def.Slot==EquipmentSlot.Body?"Defence":"Speed";
        hoverDetail.currentIcon.sprite=statIcons[def.Slot==EquipmentSlot.Weapon?1:def.Slot==EquipmentSlot.Body?2:3];hoverDetail.currentValue.text=EquipmentRules.Effect(def,level);
        hoverDetail.setInfo.text="";hoverDetail.setProgress.text="";hoverDetail.status.text=item==null?"":"Owned";
        foreach(var card in hoverDetail.setBonusCards)card.gameObject.SetActive(false);
        foreach(var pip in hoverDetail.setProgressPips)pip.gameObject.SetActive(false);
        hoverDetail.equip.gameObject.SetActive(false);hoverDetail.upgrade.gameObject.SetActive(false);hoverDetail.upgradeCaption.SetActive(false);hoverDetail.close.gameObject.SetActive(phone);
        if (phone) keyboard.Open(new[] { hoverDetail.close }, () => HideHover());
    }
    public void MoveHover(LootShopItemUI source,Vector2 position){if(hoverSource==source)hoverDetail.MoveHoverPreview(position);}
    public void HideHover(LootShopItemUI source=null){if(source&&source!=hoverSource)return;hoverSource=null;if(hoverDetail)hoverDetail.gameObject.SetActive(false);}
    public void Prepare(int count){
        if(busy)return;
        HideHover();informationPanel.SetActive(false);
        var error=service.LootError(count);if(error!=null){status.text=error;return;}
        pendingCount=count;requestId=Guid.NewGuid().ToString("N");busy=true;Refresh();
        confirmationText.text=$"Open {count} chest{(count==1?"":"s")}?";
        confirmCost.text=count.ToString();
        confirm.interactable=true;
        confirmation.SetActive(true);keyboard.Open(new[]{cancel,confirm},Cancel);
    }
    void PrepareTicketExchange(){
        if(busy||!ticketExchange)return;
        HideHover();
        if(!ticketExchange.Open(service,addTicket,FinishTicketExchange))return;
        busy=true;
        keyboard.enabled=false;
        Refresh();
    }
    void FinishTicketExchange(int purchased){
        if(!this||!isActiveAndEnabled)return;
        busy=false;
        Refresh();
        if(purchased>0)status.text=$"+{purchased} Boss Ticket{(purchased==1?"":"s")}";
        FocusMain();
    }
    void Cancel(){confirmation.SetActive(false);busy=false;pendingCount=0;requestId=null;Refresh();FocusMain();}
    public async void Purchase(){
        if(!confirmation.activeSelf||pendingCount==0||!confirm.interactable)return;
        confirm.interactable=false;
        try {
            var result = await service.DrawLootAsync(pendingCount,requestId);
            if (!this || !isActiveAndEnabled) return;
            var receipt = result.Value;
            if(!result.Succeeded){
                confirmationText.text=service.LastError+"\nRetry or cancel. No chest result has been delivered.";return;
            }
            pendingCount=0;requestId=null;confirmation.SetActive(false);Show(receipt,true);
        } finally {if(confirm)confirm.interactable=true;}
    }
    void Show(LootReceipt receipt,bool animate){
        if(receipt==null)return;
        HideHover();shown=receipt;busy=true;Refresh();StopAnimation();playRewardSound=animate;RevealedCount=0;
        foreach(Transform child in results){child.gameObject.SetActive(false);Destroy(child.gameObject);}revealedItems.Clear();
        foreach(var drop in receipt.drops){
            var def=EquipmentRules.Find(drop.itemId);var cell=Instantiate(resultTemplate,results);
            cell.icon.sprite=art.Icon(def.Id);cell.title.text=def.Name;cell.Bind(this,def.Id);
            cell.background.color=Tint(def.Tier);
            cell.description.text=drop.duplicateFish>0?"+"+drop.duplicateFish:"NEW";
            cell.fishIcon.gameObject.SetActive(drop.duplicateFish>0);cell.slotIcon.sprite=slotIcons[(int)def.Slot];
            cell.visibility.alpha=0;cell.visibility.interactable=false;cell.visibility.blocksRaycasts=false;
            cell.gameObject.SetActive(true);revealedItems.Add(cell);
        }
        resultTitle.text="";
        reveal.SetActive(true);results.gameObject.SetActive(true);done.gameObject.SetActive(false);skip.gameObject.SetActive(true);chest.gameObject.SetActive(true);
        keyboard.Open(new[]{skip},FinishReveal);
        if(animate&&!UiMotion.Reduced)animation=StartCoroutine(OpenChest());else FinishReveal();
    }
    void UpdateChestFrame(Sprite[] frames,float age){
        ChestFrameIndex=Mathf.Min(frames.Length-1,(int)(age/openingSeconds*frames.Length));
        if(ChestFrameIndex>=0)ApplyChestFrame(frames[ChestFrameIndex]);
    }
    IEnumerator OpenChest(){
        var frames=art.Opening(shown.drops.Max(d=>EquipmentRules.Find(d.itemId).Tier));
        float started=Time.unscaledTime;
        float releaseTime=openingSeconds*art.releaseFrame/Mathf.Max(1,frames.Length);
        while(Time.unscaledTime-started<releaseTime){
            UpdateChestFrame(frames,Time.unscaledTime-started);yield return null;
        }
        Canvas.ForceUpdateCanvases();LayoutRebuilder.ForceRebuildLayoutImmediate(results);
        float duration=shown.count==10?tenFlightSeconds:flightSeconds;
        for(int i=0;i<revealedItems.Count;i++){
            var cell=revealedItems[i];flyingIcon.sprite=cell.icon.sprite;flyingIcon.gameObject.SetActive(true);
            var parent=(RectTransform)flyingIcon.transform.parent;
            Vector3 start=chestCanvasOffset+new Vector2(0,-40);
            var target=parent.InverseTransformPoint(cell.icon.rectTransform.TransformPoint(cell.icon.rectTransform.rect.center));
            float flightStarted=Time.unscaledTime;
            while(Time.unscaledTime-flightStarted<duration){
                UpdateChestFrame(frames,Time.unscaledTime-started);
                float t=Mathf.Clamp01((Time.unscaledTime-flightStarted)/duration),ease=t*t*(3-2*t);
                var point=Vector3.Lerp(start,target,ease);point.y+=Mathf.Sin(t*Mathf.PI)*150;
                flyingIcon.rectTransform.localPosition=point;flyingIcon.rectTransform.localScale=Vector3.one*Mathf.Lerp(.35f,1,ease);
                yield return null;
            }
            flyingIcon.gameObject.SetActive(false);cell.visibility.alpha=1;RevealedCount++;
            cell.icon.GetComponent<JuicyButtonMesh>()?.PlayRewardPulse();
            if(EquipmentRules.Find(shown.drops[i].itemId).Tier==3)cell.revealEffect?.Play();
            if(playRewardSound)SettingsAudio.Instance?.PlayEquipmentClaim();
            float landed=Time.unscaledTime;
            while(Time.unscaledTime-landed<flightGap){UpdateChestFrame(frames,Time.unscaledTime-started);yield return null;}
        }
        while(Time.unscaledTime-started<openingSeconds){UpdateChestFrame(frames,Time.unscaledTime-started);yield return null;}
        playRewardSound=false;
        animation=null;FinishReveal();
    }
    void ApplyChestFrame(Sprite frame){
        chest.sprite=frame;chest.preserveAspect=false;chest.raycastTarget=false;
        var rect=chest.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
        rect.sizeDelta=frame.rect.size*chestFrameScale;
        // The imported sprites are trimmed. Reconstruct their position on the
        // original PNG canvas instead of stretching each trim to the same box.
        var sourceCenter=art.frameCanvasSize*.5f;
        rect.anchoredPosition=chestCanvasOffset+(frame.rect.center-sourceCenter)*chestFrameScale;
    }
    void StopAnimation(){if(animation!=null)StopCoroutine(animation);animation=null;if(flyingIcon){flyingIcon.gameObject.SetActive(false);flyingIcon.rectTransform.localScale=Vector3.one;}foreach(var item in revealedItems)if(item)item.icon.GetComponent<JuicyButtonMesh>()?.ResetRewardPulse();}
    public void FinishReveal(){
        StopAnimation();skip.gameObject.SetActive(false);results.gameObject.SetActive(true);done.gameObject.SetActive(true);
        var frames=art.Opening(shown.drops.Max(d=>EquipmentRules.Find(d.itemId).Tier));if(frames.Length>0)ApplyChestFrame(frames[frames.Length-1]);chest.gameObject.SetActive(true);
        foreach(var item in revealedItems){item.visibility.alpha=1;item.visibility.interactable=true;item.visibility.blocksRaycasts=true;}RevealedCount=revealedItems.Count;
        for(int i=0;i<revealedItems.Count;i++)if(EquipmentRules.Find(shown.drops[i].itemId).Tier==3)revealedItems[i].revealEffect?.Play();
        if(playRewardSound){playRewardSound=false;SettingsAudio.Instance?.PlayEquipmentClaim();}
        keyboard.Open(new[]{done}.Concat(revealedItems.Select(c=>c.button)).ToArray(),CloseResults);
    }
    void StopRevealEffects(){foreach(var item in revealedItems)if(item)item.revealEffect?.Stop();}
    void CloseResults(){HideHover();StopAnimation();StopRevealEffects();reveal.SetActive(false);busy=false;Refresh();FocusMain();}
    public void Close(){if(hoverSource){HideHover();return;}if(informationPanel.activeSelf){CloseInformation();return;}if(confirmation.activeSelf){Cancel();return;}if(reveal.activeSelf){if(Revealing)FinishReveal();else CloseResults();return;}gameObject.SetActive(false);}
    public static Color Tint(int tier)=>tier==3?new Color32(255,237,170,255):tier==2?new Color32(235,212,255,255):new Color32(187,240,255,255);
}
