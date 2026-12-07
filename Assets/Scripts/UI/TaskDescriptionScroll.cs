using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// TMP consumes the wheel over multiline fields, even when the input shows all its text.
internal sealed class TaskDescriptionScroll : MonoBehaviour, IScrollHandler
{
    public ScrollRect FormScroll { private get; set; }

    public void OnScroll(PointerEventData eventData) => FormScroll.OnScroll(eventData);
}
