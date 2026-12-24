using UnityEngine;
using UnityEngine.UI;

// The phone surfaces use the SimpleCasual frame and button artwork. All
// measurements here are in the receiving RectTransform's local units.
public sealed class MobileTheme : ScriptableObject
{
    [SerializeField] private Sprite softFrame, oval, roundButton, disc, ring;
    [SerializeField] private Sprite checkOff, checkOn;

    public static readonly Color Navy = new Color32(42, 73, 122, 255);
    public static readonly Color Mist = new Color32(230, 242, 255, 255);
    public static readonly Color Sky = new Color32(198, 229, 255, 255);
    public static readonly Color Action = new Color32(48, 204, 255, 255);
    public static readonly Color Muted = new Color32(91, 115, 150, 255);
    public static readonly Color Danger = new Color32(255, 227, 232, 255);
    public static readonly Color DangerInk = new Color32(158, 37, 63, 255);
    public static readonly Color Shade = new Color32(23, 59, 109, 33);
    public static readonly Color Scrim = new Color32(13, 32, 61, 128);
    public static readonly Color Apricot = new Color32(255, 180, 98, 255);

    private static MobileTheme current;
    private static MobileTheme Art => current ? current : current = Resources.Load<MobileTheme>("UI/MobileTheme");

    public static void Surface(Image image, float radius, Color color)
    {
        if (!image) return;
        Slice(image, Art.softFrame, radius, color);
    }

    public static void Bounds(Transform control, float left, float bottom, float right, float top)
    {
        var rect = (RectTransform)control;
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    public static void Pill(Image image, float height, Color color)
    {
        if (!image) return;
        Slice(image, Art.oval, height * .5f, color);
    }

    public static void Circle(Image image, Color color, bool raised = false)
    {
        if (!image) return;
        Face(image, raised ? Art.roundButton : Art.disc, color, Image.Type.Simple);
    }

    public static void CheckRing(Image image, Color color)
    {
        if (image) Face(image, Art.ring, color, Image.Type.Simple);
    }

    public static void CalendarCheck(Toggle toggle)
    {
        // Toggle_Check_Light overlays a full-size tick on the empty frame.
        // Keep the existing Toggle in charge of the transition and input.
        if (toggle.graphic is not Image mark) return;
        Face(toggle.image, Art.checkOff, Color.white, Image.Type.Simple);
        Face(mark, Art.checkOn, Color.white, Image.Type.Simple);
        Bounds(mark.transform, 0, 0, 1, 1);
        mark.raycastTarget = false;
    }

    public static void SubtaskToggle(Toggle toggle, float unit)
    {
        // The authored check consisted of two fixed-size graphics. Make the
        // checkmark itself the toggled graphic so the off state is empty.
        Surface(toggle.image, 8 * unit, Sky);
        var face = toggle.transform.Find("On");
        if (!face || !face.Find("On (1)") || !face.Find("On")) return;
        var mark = face.Find("On (1)").GetComponent<Image>();
        face.Find("On").GetComponent<Image>().enabled = false;
        TaskUIBuilder.Stretch((RectTransform)face);
        TaskUIBuilder.Stretch(mark.rectTransform, 4 * unit, 4 * unit, 4 * unit, 4 * unit);
        mark.color = Navy;
        mark.raycastTarget = false;
        toggle.graphic = mark;
        mark.CrossFadeAlpha(toggle.isOn ? 1 : 0, 0, true);
    }

    private static void Slice(Image image, Sprite sprite, float radius, Color color)
    {
        Face(image, sprite, color, Image.Type.Sliced);
        float multiplier = sprite.border.x / Mathf.Max(1, radius);
        if (!Mathf.Approximately(image.pixelsPerUnitMultiplier, multiplier))
            image.pixelsPerUnitMultiplier = multiplier;
    }

    private static void Face(Image image, Sprite sprite, Color color, Image.Type type)
    {
        image.sprite = sprite;
        image.type = type;
        image.preserveAspect = type == Image.Type.Simple;
        image.color = color;
    }

    // Keep the existing Button and JuicyButton. Prevent a rectangular hover
    // sprite from covering the new silhouette on pointer or keyboard input.
    public static void TintStates(Selectable control)
    {
        if (!control || control.transition != Selectable.Transition.SpriteSwap) return;
        control.transition = Selectable.Transition.ColorTint;
        if (control.image) control.image.overrideSprite = null;
        var states = ColorBlock.defaultColorBlock;
        states.highlightedColor = new Color32(236, 247, 255, 255);
        states.selectedColor = states.highlightedColor;
        states.pressedColor = new Color32(206, 227, 252, 255);
        states.disabledColor = new Color32(205, 215, 226, 178);
        states.fadeDuration = .08f;
        control.colors = states;
    }

    public static void Lift(Image image, float depth)
    {
        if (!image) return;
        if (!image.TryGetComponent<Shadow>(out var effect))
            effect = image.gameObject.AddComponent<Shadow>();
        effect.effectColor = Shade;
        effect.effectDistance = Vector2.down * depth;
    }
}
