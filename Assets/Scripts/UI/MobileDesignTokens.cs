using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared mobile design tokens and layout helpers referenced by adaptive phone layouts.
/// Values are expressed in logical dp/sp and scaled by device density and canvas scale.
/// </summary>
public static class MobileDesignTokens
{
    // Touch targets (dp)
    public const float MinTouchTarget = 48f;
    public const float PrimaryButtonHeight = 56f;
    public const float SecondaryButtonHeight = 48f;
    public const float ListRowHeight = 52f;
    public const float IconButtonSize = 48f;
    public const float BottomBarBaseHeight = 66f;
    public static float DockInset(bool landscape) => landscape ? 68f : BottomBarBaseHeight + 16f;
    public const float BottomBarMinHeight = 96f;
    public const float MoreRowHeight = 56f;

    // Spacing (dp)
    public const float SpacingXS = 4f;
    public const float SpacingS = 8f;
    public const float SpacingM = 16f;
    public const float SpacingL = 24f;
    public const float SpacingXL = 32f;

    // Typography (sp)
    public const float FontCaption = 14f;
    public const float FontBody = 16f;
    public const float FontSubhead = 18f;
    public const float FontTitle = 22f;
    public const float FontDisplay = 28f;
    public const float FontTimer = 42f;

    // Cards & Containers (dp)
    public const float CardPadding = 16f;
    public const float CardGap = 16f;
    public const float TouchBuffer = 8f;
    public const float PopupInset = 16f;
    public const float BottomSheetMinHeight = 200f;

    // Equipment grid (dp)
    public const float EquipmentSlotSize = 68f;
    public const float InventoryCellSize = 72f;

    /// <summary>
    /// Converts a logical dp/sp measurement into local Canvas units.
    /// </summary>
    public static float Dp(float dp, float density, float canvasScale)
        => dp * Mathf.Max(0.5f, density) / Mathf.Max(0.01f, canvasScale);

    public static float Units(Transform control)
    {
        if (!MobileMainNavigation.UseAdaptiveLayout) return 0;
        var canvas = control.GetComponentInParent<Canvas>(true);
        return canvas ? Dp(1, MobileMainNavigation.DisplayDensity, canvas.rootCanvas.scaleFactor) : 0;
    }

    private static readonly ConditionalWeakTable<TMP_Text, FontSize> AuthoredFonts = new();
    private static readonly ConditionalWeakTable<UnityEngine.Object, Height> AuthoredHeights = new();

    private sealed class FontSize
    {
        public readonly float Size, Minimum, Maximum;

        public FontSize(TMP_Text label)
        {
            Size = label.fontSize;
            Minimum = label.fontSizeMin;
            Maximum = label.fontSizeMax;
        }
    }

    private sealed class Height
    {
        public readonly float Value;
        public Height(float value) => Value = value;
    }

    public static void MinimumFont(TMP_Text label, float size)
    {
        if (!label || size <= 0) return;
        var authored = AuthoredFonts.GetValue(label, static text => new FontSize(text));
        label.fontSize = Mathf.Max(authored.Size, size);
        if (!label.enableAutoSizing) return;
        label.fontSizeMax = Mathf.Max(authored.Maximum, size);
        label.fontSizeMin = Mathf.Max(authored.Minimum, size);
    }

    public static void MinimumHeight(RectTransform control, float height)
    {
        if (!control || height <= 0) return;
        var layout = control.parent.GetComponent<HorizontalOrVerticalLayoutGroup>();
        bool controlled = layout && layout.childControlHeight;
        var element = control.GetComponent<LayoutElement>();
        if (controlled && (!element || !element.ignoreLayout))
        {
            if (!element) element = control.gameObject.AddComponent<LayoutElement>();
            var authored = AuthoredHeights.GetValue(element, static item => new Height(((LayoutElement)item).minHeight));
            element.minHeight = Mathf.Max(authored.Value, height);
        }
        else if (control.anchorMin.y == control.anchorMax.y)
        {
            var authored = AuthoredHeights.GetValue(control, static item => new Height(((RectTransform)item).rect.height));
            float target = Mathf.Max(authored.Value, height);
            if (!Mathf.Approximately(control.rect.height, target))
                control.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, target);
        }
    }

    public static void MinimumHitArea(Graphic graphic, float side, float maximumPadding)
    {
        if (!graphic || side <= 0) return;
        var rect = graphic.rectTransform.rect;
        float x = Mathf.Clamp((side - rect.width) / 2, 0, maximumPadding);
        float y = Mathf.Clamp((side - rect.height) / 2, 0, maximumPadding);
        graphic.raycastPadding = new Vector4(-x, -y, -x, -y);
    }

    public static bool IsPortrait => Screen.safeArea.height >= Screen.safeArea.width;
    internal static bool IsShortLandscape => !IsPortrait && Screen.safeArea.height < 420 * MobileMainNavigation.DisplayDensity;

    /// <summary>
    /// Enlarges a TMP_Text element for mobile readability while recording its original style for restoration.
    /// </summary>
    public static void EnlargeText(
        TMP_Text label,
        float targetSize,
        Dictionary<TMP_Text, (float size, float min, float max, bool auto)> cache)
    {
        if (!label) return;
        if (cache != null && !cache.ContainsKey(label))
        {
            cache.Add(label, (label.fontSize, label.fontSizeMin, label.fontSizeMax, label.enableAutoSizing));
        }

        label.enableAutoSizing = true;
        label.fontSizeMax = Mathf.Max(targetSize, cache != null && cache.TryGetValue(label, out var orig) ? orig.size : label.fontSize);
        label.fontSizeMin = Mathf.Min(label.fontSizeMax, targetSize);
        label.fontSize = label.fontSizeMax;
    }

    /// <summary>
    /// Restores cached TMP_Text font settings when leaving compact mobile layout.
    /// </summary>
    public static void RestoreTextStyles(
        Dictionary<TMP_Text, (float size, float min, float max, bool auto)> cache)
    {
        if (cache == null) return;
        foreach (var entry in cache)
        {
            var text = entry.Key;
            if (!text) continue;
            var style = entry.Value;
            text.fontSize = style.size;
            text.fontSizeMin = style.min;
            text.fontSizeMax = style.max;
            text.enableAutoSizing = style.auto;
        }
    }

    /// <summary>
    /// Triggers a subtle Android haptic tap when supported; no-op on other platforms.
    /// </summary>
    public static void TriggerTapHaptic()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            using var window = activity.Call<AndroidJavaObject>("getWindow");
            using var decor = window.Call<AndroidJavaObject>("getDecorView");
            // HapticFeedbackConstants.KEYBOARD_TAP = 3, FLAG_IGNORE_VIEW_SETTING = 1
            decor.Call<bool>("performHapticFeedback", 3, 1);
        }
        catch (System.Exception)
        {
            // Ignore on devices/emulators without haptic support.
        }
#endif
    }
}
