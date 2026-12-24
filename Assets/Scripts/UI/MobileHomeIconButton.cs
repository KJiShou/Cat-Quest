using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class MobileHomeIconButton : Button
{
    [SerializeField] private GameObject holdLabel;
    private const float HoldSeconds = .4f;
    private int? heldPointer, tapPointer;
    private double revealAt;

    public override void OnPointerDown(PointerEventData eventData)
    {
        if (heldPointer.HasValue || eventData.button != PointerEventData.InputButton.Left || !IsInteractable()) return;
        base.OnPointerDown(eventData);
        heldPointer = eventData.pointerId;
        tapPointer = null;
        // A slow frame before the press must not count toward a long hold.
        revealAt = Time.realtimeSinceStartupAsDouble + HoldSeconds;
    }

    private void Update()
    {
        if (!heldPointer.HasValue) return;
        if (!IsInteractable()) ClearPress();
        else if (!holdLabel.activeSelf && Time.realtimeSinceStartupAsDouble >= revealAt) holdLabel.SetActive(true);
    }

    public override void OnPointerUp(PointerEventData eventData)
    {
        if (heldPointer != eventData.pointerId)
        {
            if (!heldPointer.HasValue) base.OnPointerUp(eventData);
            return;
        }
        base.OnPointerUp(eventData);
        bool tap = !holdLabel.activeSelf && Time.realtimeSinceStartupAsDouble < revealAt;
        ClearPress();
        if (tap) tapPointer = eventData.pointerId;
    }

    public override void OnPointerClick(PointerEventData eventData)
    {
        if (tapPointer != eventData.pointerId) return;
        tapPointer = null;
        base.OnPointerClick(eventData);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        base.OnPointerExit(eventData);
        if (heldPointer == eventData.pointerId) ClearPress();
    }

    protected override void OnDisable()
    {
        ClearPress();
        base.OnDisable();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) ClearPress();
    }

    private void ClearPress()
    {
        heldPointer = tapPointer = null;
        if (holdLabel) holdLabel.SetActive(false);
    }
}
