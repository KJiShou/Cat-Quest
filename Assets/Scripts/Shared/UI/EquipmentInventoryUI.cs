using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Editable SimpleCasual inventory surface; EquipmentPageUI owns actions and data.
[ExecuteAlways]
public sealed class EquipmentInventoryUI : MonoBehaviour
{
    public RectTransform backpack;
    public ScrollRect scroll;
    public GridLayoutGroup grid;
    public Button[] filters;
    public Image[] filterIcons;
    public GameObject[] filterFocus;
    public Button autoSelect;
    public TMP_Text notice;
    public EquipmentInventoryItemUI itemTemplate;
    public GameObject emptyTemplate;
    public Sprite[] tierBackgrounds;
    public GameObject emptyState;
    public TMP_Text emptyHeading, emptyMessage, emptyActionLabel;
    public Button emptyAction;
    public Image emptyIcon;
    public Sprite[] emptyStateIcons;
    public GameObject autoSelectFeedback, autoSelectRuleHint;
    public TMP_Text autoSelectPowerDelta;
    public int VisibleItemCount { get; private set; }
    GameObject lastSelection;
    public int Columns=>Mathf.Max(1,grid.constraintCount);
    public int Rows => Mathf.Max(4, Mathf.CeilToInt(VisibleItemCount / (float)Columns));
    public void SetVisibleItemCount(int count) => VisibleItemCount = count;

    const float MobileSpacing = .18f;
    internal float FitPhoneGrid(float width, float units)
    {
        int maxColumns = MobileDesignTokens.IsPortrait ? 3 : 4;
        grid.constraintCount = Mathf.Clamp(Mathf.FloorToInt((width / units + 8) / 80), 2, maxColumns);
        float side = Mathf.Min(MobileDesignTokens.InventoryCellSize * units,
            width / (Columns + (Columns - 1) * MobileSpacing));
        grid.cellSize = Vector2.one * side;
        grid.spacing = Vector2.one * (side * MobileSpacing);
        float height = side * (Rows + (Rows - 1) * MobileSpacing);
        backpack.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        return height;
    }

    public void ShowAutoSelectRule(BaseEventData eventData)
    {
        if (isActiveAndEnabled && autoSelect && autoSelect.gameObject.activeInHierarchy && autoSelectRuleHint)
            autoSelectRuleHint.SetActive(true);
    }
    public void HideAutoSelectRule(BaseEventData eventData)
    {
        if (autoSelectRuleHint) autoSelectRuleHint.SetActive(false);
    }
    void OnDisable() => HideAutoSelectRule(null);
    void OnApplicationFocus(bool focused) { if (!focused) HideAutoSelectRule(null); }
    void Update()
    {
        if (Application.IsPlaying(gameObject) && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            HideAutoSelectRule(null);
    }

    void LateUpdate()
    {
        // On compact phones the page scrolls the entire grid as one surface.
        if (scroll && !scroll.enabled) return;
        var viewport=scroll?scroll.viewport:backpack;
        float units = Application.IsPlaying(gameObject) ? MobileDesignTokens.Units(viewport) : 0;
        if (units > 0 && grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount)
        {
            int maxColumns = MobileDesignTokens.IsPortrait ? 3 : 4;
            float usableWidth = viewport.rect.width / units;
            grid.constraintCount = Mathf.Clamp(Mathf.FloorToInt((usableWidth + 8) / 80), 2, maxColumns);
        }
        float spacingRatio = units > 0 ? MobileSpacing : 0.15f;
        float side=Mathf.Max(0,Mathf.Min(viewport.rect.width/(Columns+(Columns-1)*spacingRatio),viewport.rect.height/4.45f));
        if (units > 0)
            side = Mathf.Max(side, Mathf.Min(viewport.rect.width / (Columns + (Columns - 1) * spacingRatio),
                MobileDesignTokens.InventoryCellSize * units));
        grid.cellSize=Vector2.one*side;
        grid.spacing=Vector2.one*(side*spacingRatio);
        if(scroll){
            float height=Mathf.Max(viewport.rect.height,side*(Rows+(Rows-1)*spacingRatio));
            if(Mathf.Abs(backpack.rect.height-height)>.1f)backpack.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,height);
            var selected=EventSystem.current?EventSystem.current.currentSelectedGameObject:null;
            if(Application.IsPlaying(gameObject)&&selected&&selected!=lastSelection&&selected.activeInHierarchy&&selected.transform.IsChildOf(backpack)){
                var item=selected.GetComponentInParent<EquipmentInventoryItemUI>();
                var bounds=RectTransformUtility.CalculateRelativeRectTransformBounds(viewport,item?item.transform:selected.transform);
                float delta=bounds.min.y<viewport.rect.yMin?viewport.rect.yMin-bounds.min.y:bounds.max.y>viewport.rect.yMax?viewport.rect.yMax-bounds.max.y:0;
                if(delta!=0){scroll.StopMovement();var p=backpack.anchoredPosition;p.y=Mathf.Clamp(p.y+delta,0,Mathf.Max(0,height-viewport.rect.height));backpack.anchoredPosition=p;}
            }
            lastSelection=selected;
        }
    }
}
