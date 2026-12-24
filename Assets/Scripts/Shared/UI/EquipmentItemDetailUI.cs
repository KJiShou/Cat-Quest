using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Linq;

// Serialized SimpleCasual detail view. Rules and actions remain in EquipmentPageUI.
[DefaultExecutionOrder(100)]
public sealed class EquipmentItemDetailUI : MonoBehaviour, IPointerClickHandler
{
    public RectTransform card;
    public TMP_Text itemName, tier, level, currentLabel, currentValue, nextValue, setInfo, status, equipLabel, price;
    public Image itemIcon, currentIcon, nextIcon, grade;
    public Image itemBackground;
    public LootRevealEffect equipmentEffect;
    public TMP_Text abilityText;
    public Image abilityIcon;
    public Sprite[] abilityIcons;
    public void ShowAbility(EquipmentDefinition definition){
        int ability=(int)EquipmentRules.Ability(definition);
        if(abilityText){abilityText.text=EquipmentRules.AbilityDescription(definition);abilityText.gameObject.SetActive(ability>0);}
        if(abilityIcon){abilityIcon.gameObject.SetActive(ability>0);abilityIcon.sprite=ability>0&&abilityIcons!=null&&ability<abilityIcons.Length?abilityIcons[ability]:null;}
    }
    public Button close, equip, upgrade;
    public EquipmentBulkUpgradeUI bulkUpgrade;
    public GameObject upgradeCaption;
    public Sprite[] tierLabels;
    public TMP_Text setProgress;
    public TMP_Text[] setBonusValues, setBonusTitles;
    public Image[] setBonusCards, setProgressPips;
    public void ShowSet(int tierIndex,int pieces)
    {
        if(equipmentEffect){if(tierIndex==3)equipmentEffect.Play();else equipmentEffect.Stop();}
        var accent=tierIndex==1?new Color32(67,164,240,255):tierIndex==2?new Color32(170,100,225,255):new Color32(235,174,42,255);
        grade.sprite=tierLabels[tierIndex-1];grade.color=Color.white;
        if(itemBackground)itemBackground.color=LootShopUI.Tint(tierIndex);
        tier.color=tierIndex==3?new Color32(113,76,17,255):Color.white;
        setProgress.text=$"{pieces}/3 equipped";
        for(int i=0;i<setProgressPips.Length;i++)setProgressPips[i].color=i<pieces?accent:new Color32(221,226,239,255);
        setBonusValues[0].text=$"+{tierIndex*5}% HP";
        setBonusValues[1].text=$"+{tierIndex} ATK  +{tierIndex} DEF  +{tierIndex*.02:0.00} ASPD";
        for(int i=0;i<2;i++){
            bool active=pieces>=i+2;
            setBonusTitles[i].text=$"{i+2} PIECES";
            setBonusTitles[i].color=active?new Color32(15,88,153,255):new Color32(132,145,164,255);
            setBonusValues[i].color=active?new Color32(17,65,114,255):new Color32(111,123,143,255);
            setBonusCards[i].color=active?new Color32(110,205,255,255):new Color32(244,244,250,255);
        }
    }

    GameObject previousSelection;
    public event System.Action Closed;
    public bool IsHoverPreview { get; private set; }
    Vector2 pointerPosition, modalPosition;
    [SerializeField] Image backdrop;
    GraphicRaycaster raycaster;
    CanvasGroup inputGroup;
    bool cachedPresentation, backdropEnabled, raycasterEnabled, blocksRaycasts, interactable;
    Vector2 authoredCardSize;
    float authoredHeight;
    RectTransform[] contentRects;
    Vector2[] authoredPositions, authoredSizes;
    Graphic[] contentGraphics;
    readonly Vector3[] contentCorners = new Vector3[4];
    bool fitHoverContent;

    void SizeHoverCard(float height)
    {
        float removed = authoredHeight - height;
        card.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
        // Preserve each child's authored distance from the top, including stretched
        // children. Only the unused bottom of the card moves.
        for(int i=0;i<contentRects.Length;i++){
            var rect=contentRects[i];
            float anchor=Mathf.Lerp(rect.anchorMin.y,rect.anchorMax.y,rect.pivot.y);
            rect.sizeDelta=authoredSizes[i]+new Vector2(0,removed*(rect.anchorMax.y-rect.anchorMin.y));
            rect.anchoredPosition=authoredPositions[i]+new Vector2(0,removed*(anchor-1));
        }
    }
    void FitHoverContent()
    {
        float bottom=card.rect.yMax;
        foreach(var graphic in contentGraphics){
            if(!graphic||!graphic.isActiveAndEnabled||graphic.transform==card)continue;
            if(graphic is TMP_Text text){
                if(string.IsNullOrWhiteSpace(text.text))continue;
                text.ForceMeshUpdate();
                var bounds=text.textBounds;
                contentCorners[0]=text.transform.TransformPoint(bounds.min);
                contentCorners[1]=text.transform.TransformPoint(bounds.max);
                for(int i=0;i<2;i++)bottom=Mathf.Min(bottom,card.InverseTransformPoint(contentCorners[i]).y);
            }else{
                graphic.rectTransform.GetWorldCorners(contentCorners);
                for(int i=0;i<4;i++)bottom=Mathf.Min(bottom,card.InverseTransformPoint(contentCorners[i]).y);
            }
        }
        SizeHoverCard(Mathf.Min(authoredHeight,card.rect.yMax-bottom+28));
        fitHoverContent=false;
    }

    // Use the authored detail card for a non-blocking preview, without owning equipment state.
    public void SetHoverPreview(bool preview, Vector2 position = default, bool compactLoot = false)
    {
        if(!cachedPresentation){
            cachedPresentation=true;modalPosition=card.anchoredPosition;
            authoredCardSize=card.sizeDelta;authoredHeight=card.rect.height;
            contentRects=card.Cast<Transform>().Select(t=>(RectTransform)t).ToArray();
            authoredPositions=contentRects.Select(r=>r.anchoredPosition).ToArray();
            authoredSizes=contentRects.Select(r=>r.sizeDelta).ToArray();
            contentGraphics=card.GetComponentsInChildren<Graphic>(true);
            raycaster=GetComponent<GraphicRaycaster>();
            inputGroup=GetComponent<CanvasGroup>();
            backdropEnabled=backdrop&&backdrop.enabled;raycasterEnabled=raycaster&&raycaster.enabled;
            blocksRaycasts=inputGroup&&inputGroup.blocksRaycasts;interactable=inputGroup&&inputGroup.interactable;
        }
        IsHoverPreview=preview;pointerPosition=position;fitHoverContent=preview;
        if(backdrop)backdrop.enabled=!preview&&backdropEnabled;
        if(raycaster)raycaster.enabled=!preview&&raycasterEnabled;
        if(inputGroup){inputGroup.blocksRaycasts=!preview&&blocksRaycasts;inputGroup.interactable=!preview&&interactable;}
        if (!preview && MobileMainNavigation.UseAdaptiveLayout)
            LayoutPhoneCard(compactLoot);
        else if(!preview){SizeHoverCard(authoredHeight);card.sizeDelta=authoredCardSize;card.anchoredPosition=modalPosition;}
    }

    void LayoutPhoneCard(bool compactLoot)
    {
        // The shop uses the same item view as the backpack, without the
        // equip/upgrade controls or the set bonus section.
        bool readOnly = authoredHeight < 700;
        float reserved = compactLoot ? 176 : 0;
        card.sizeDelta = new Vector2(1286, (readOnly ? 670 : 948) - reserved);
        MobileTheme.Surface(card.GetComponent<Image>(), 94, Color.white);
        MobileTheme.Circle(close.image, MobileTheme.Mist);
        MobileTheme.Surface(card.Find("StatsList 1").GetComponent<Image>(), 54, MobileTheme.Mist);
        MobilePopupLayout.Place(close.transform, 1090, 12, 166, 166);
        MobilePopupLayout.Place(itemIcon.transform.parent, 46, 42, 230, 230);
        MobilePopupLayout.Place(itemName.transform, 310, 126, 780, 114);
        MobilePopupLayout.FitText(itemName, 64, 44);
        MobilePopupLayout.FitText(tier, 44, 34);
        MobilePopupLayout.Place(card.Find("StatsList 1"), 52, 294, 1182, 138);
        MobilePopupLayout.FitText(currentValue, 54, 38);
        MobilePopupLayout.FitText(currentLabel, 42, 34);
        MobilePopupLayout.Place(status.transform, 52, (readOnly ? 556 : 652) - reserved, 1182, 80);
        MobilePopupLayout.FitText(status, 44, 30);
        if (!readOnly)
        {
            MobilePopupLayout.Place(equip.transform, 48, 754 - reserved, 548, 158);
            MobileTheme.Pill(equip.image, 158, MobileTheme.Sky);
            MobileTheme.Pill(upgrade.image, 158, MobileTheme.Action);
            MobilePopupLayout.FitText(equipLabel, 56, 38);
            if (upgrade.TryGetComponent<ContentSizeFitter>(out var fitter))
                fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            MobilePopupLayout.Place(upgrade.transform, 690, 754 - reserved, 548, 158);
            MobilePopupLayout.FitText(price, 50, 34);
        }
        MobilePopupLayout.Apply(card, preferredWidth: 428);
    }
    public void MoveHoverPreview(Vector2 position){pointerPosition=position;}

    public void OnPointerClick(PointerEventData eventData)
    {
        // Only a click that starts and ends outside the card dismisses the modal.
        // The full-screen raycast surface consumes the click before it reaches the page.
        if(IsHoverPreview || (bulkUpgrade && bulkUpgrade.isActiveAndEnabled) || eventData.button != PointerEventData.InputButton.Left || eventData.dragging || !card)return;
        if(RectTransformUtility.RectangleContainsScreenPoint(card,eventData.pressPosition,eventData.pressEventCamera) ||
           RectTransformUtility.RectangleContainsScreenPoint(card,eventData.position,eventData.pressEventCamera))return;
        gameObject.SetActive(false);
    }
    void OnEnable(){if(!IsHoverPreview)previousSelection=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;}
    void OnDisable()
    {
        var events=EventSystem.current;
        if(!IsHoverPreview&&events&&events.currentSelectedGameObject&&events.currentSelectedGameObject.transform.IsChildOf(transform))
            events.SetSelectedGameObject(previousSelection&&previousSelection.activeInHierarchy?previousSelection:null);
        if(IsHoverPreview)SetHoverPreview(false);
        else Closed?.Invoke();
    }
    public void FocusActions()
    {
        var buttons=new[]{equip,upgrade,close}.Where(b=>b.gameObject.activeInHierarchy&&b.interactable).ToArray();
        for(int i=0;i<buttons.Length;i++){
            var nav=new Navigation{mode=Navigation.Mode.Explicit};
            nav.selectOnLeft=nav.selectOnUp=buttons[(i+buttons.Length-1)%buttons.Length];
            nav.selectOnRight=nav.selectOnDown=buttons[(i+1)%buttons.Length];buttons[i].navigation=nav;
        }
        if(EventSystem.current&&buttons.Length>0)EventSystem.current.SetSelectedGameObject(buttons[0].gameObject);
    }

    void LateUpdate()
    {
        if (!IsHoverPreview && MobileMainNavigation.UseAdaptiveLayout) return;
        if(IsHoverPreview&&fitHoverContent)FitHoverContent();
        var bounds = ((RectTransform)transform).rect;
        float scale = Mathf.Max(0, Mathf.Min(IsHoverPreview ? .5f : .56f, (bounds.width - 32) / card.rect.width, (bounds.height - 32) / card.rect.height));
        card.localScale = Vector3.one * scale;
        if(!IsHoverPreview)return;
        var canvas=GetComponent<Canvas>().rootCanvas;
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        if(!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,pointerPosition,camera,out var point))return;
        Vector2 size=card.rect.size*scale;
        const float gap=20,margin=12;
        float x=point.x+gap,y=point.y-gap;
        if(x+size.x>bounds.xMax-margin)x=point.x-gap-size.x;
        if(y-size.y<bounds.yMin+margin)y=point.y+gap+size.y;
        x=Mathf.Clamp(x,bounds.xMin+margin,bounds.xMax-margin-size.x);
        y=Mathf.Clamp(y,bounds.yMin+margin+size.y,bounds.yMax-margin);
        // The authored card has centred anchors/pivot. Keep them intact for click mode.
        card.anchoredPosition=new Vector2(x+size.x*.5f,y-size.y*.5f);
    }
}
