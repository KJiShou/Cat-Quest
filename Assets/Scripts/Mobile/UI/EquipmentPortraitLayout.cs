using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Adapts the Cat Home / Equipment page for both portrait and landscape phones
/// while preserving authored desktop hierarchy and restoring it when leaving compact mode.
/// </summary>
[DisallowMultipleComponent]
public sealed class EquipmentPortraitLayout : MonoBehaviour
{
    private sealed class Placement
    {
        public readonly RectTransform Rect;
        public readonly Transform Parent;
        public readonly int Index;
        private readonly Vector2 min, max, offsetMin, offsetMax, pivot;

        public Placement(RectTransform rect)
        {
            Rect = rect;
            Parent = rect.parent;
            Index = rect.GetSiblingIndex();
            min = rect.anchorMin;
            max = rect.anchorMax;
            offsetMin = rect.offsetMin;
            offsetMax = rect.offsetMax;
            pivot = rect.pivot;
        }

        public void Restore()
        {
            if (!Rect) return;
            if (Rect.parent != Parent) Rect.SetParent(Parent, false);
            Rect.SetSiblingIndex(Index);
            Rect.anchorMin = min;
            Rect.anchorMax = max;
            Rect.offsetMin = offsetMin;
            Rect.offsetMax = offsetMax;
            Rect.pivot = pivot;
        }
    }

    private RectTransform pageRect, equipmentSurface;
    private Canvas canvas;
    private MobileMainNavigation navigation;
    private EquipmentInventoryUI inventory;
    private EquipmentStatsUI stats;
    private CharacterHomePreview preview;
    private MobileWeaponPreview weaponPreview;
    private string queuedWeapon;
    private RectTransform previewSection, gearSection, statsSection, inventorySection;
    private ScrollRect portraitScroll;
    private RectTransform viewport, content;
    private readonly List<Placement> placements = new();
    private readonly Dictionary<RectTransform, Placement> controls = new();
    private readonly Dictionary<TMP_Text, (float size, float min, float max, bool auto)> fonts = new();

    private bool initialized;
    private bool mobileActive;
    private bool lastPortrait;
    private float lastWidth, lastHeight, lastUnits;

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        pageRect = (RectTransform)transform;
        equipmentSurface = transform.Find("EquipmentSurface") as RectTransform;
        var rootCanvas = GetComponentInParent<Canvas>();
        canvas = rootCanvas ? rootCanvas.rootCanvas : null;
        navigation = canvas ? canvas.GetComponentInChildren<MobileMainNavigation>(true) : null;

        inventory = GetComponentInChildren<EquipmentInventoryUI>(true);
        stats = GetComponentInChildren<EquipmentStatsUI>(true);
        preview = GetComponentInChildren<CharacterHomePreview>(true);
        previewSection = preview ? FindTopLevelSection(preview.transform) : null;
        statsSection = stats ? FindTopLevelSection(stats.transform) : null;
        inventorySection = inventory ? FindTopLevelSection(inventory.transform) : null;
        var gearObj = equipmentSurface ? equipmentSurface.Find("Gear") : transform.Find("Gear");
        gearSection = gearObj ? gearObj as RectTransform : null;

        foreach (var section in new[] { previewSection, gearSection, statsSection, inventorySection })
        {
            if (section && !placements.Exists(p => p.Rect == section))
                placements.Add(new Placement(section));
        }

        var container = new GameObject("Equipment Mobile Viewport", typeof(RectTransform),
            typeof(RectMask2D), typeof(Image), typeof(ScrollRect));
        container.layer = gameObject.layer;
        viewport = (RectTransform)container.transform;
        viewport.SetParent(pageRect, false);
        viewport.SetAsFirstSibling();
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = viewport.offsetMax = Vector2.zero;
        container.GetComponent<Image>().color = Color.clear;

        portraitScroll = container.GetComponent<ScrollRect>();
        portraitScroll.horizontal = false;
        portraitScroll.movementType = ScrollRect.MovementType.Clamped;
        portraitScroll.scrollSensitivity = 28;
        portraitScroll.viewport = viewport;

        var contentGo = new GameObject("Equipment Mobile Content", typeof(RectTransform));
        contentGo.layer = gameObject.layer;
        content = (RectTransform)contentGo.transform;
        content.SetParent(viewport, false);
        content.anchorMin = Vector2.up;
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.offsetMin = content.offsetMax = Vector2.zero;
        portraitScroll.content = content;
        container.SetActive(false);
    }

    private RectTransform FindTopLevelSection(Transform child)
    {
        Transform current = child;
        var root = equipmentSurface ? equipmentSurface : transform;
        if (!child.IsChildOf(root)) return null;
        while (current && current.parent != root)
            current = current.parent;
        return current as RectTransform;
    }

    internal void PreviewWeapon(string id)
    {
        if (weaponPreview) weaponPreview.StopPreview();
        queuedWeapon = mobileActive && !UiMotion.Reduced ? id : null;
    }

    private void OnDisable() => queuedWeapon = null;

    private void TryShowWeapon()
    {
        // A detail modal stays open for upgrades. Show one swing once the
        // player can see the cat, without dismissing it or moving the scroll.
        if (string.IsNullOrEmpty(queuedWeapon) || !preview || !preview.isActiveAndEnabled ||
            navigation.EquipmentDialogOpen()) return;
        var rect = (RectTransform)preview.transform;
        if (!viewport.rect.Contains(viewport.InverseTransformPoint(rect.TransformPoint(rect.rect.center)))) return;
        string id = queuedWeapon;
        queuedWeapon = null;
        if (UiMotion.Reduced || GameDataManager.Instance.Service.EquippedItem(EquipmentSlot.Weapon) != id) return;
        if (!weaponPreview) weaponPreview = preview.gameObject.AddComponent<MobileWeaponPreview>();
        weaponPreview.Play(preview, id);
    }

    private void LateUpdate()
    {
        if (!MobileMainNavigation.UseAdaptiveLayout) return;
        EnsureInitialized();
        if (!navigation || !canvas) return;

        bool compact = navigation.IsCompact;
        if (compact != mobileActive)
            Switch(compact);
        if (!compact) return;
        TryShowWeapon();

        bool isPortrait = navigation.IsPortraitPhone;
        float units = MobileDesignTokens.Dp(1f, MobileMainNavigation.DisplayDensity, canvas.scaleFactor);
        var size = pageRect.rect.size;
        if (isPortrait == lastPortrait && Mathf.Approximately(size.x, lastWidth)
            && Mathf.Approximately(size.y, lastHeight) && Mathf.Approximately(units, lastUnits))
            return;

        if (lastPortrait != isPortrait)
        {
            portraitScroll.StopMovement();
            content.anchoredPosition = Vector2.zero;
        }
        lastPortrait = isPortrait;
        lastWidth = size.x;
        lastHeight = size.y;
        lastUnits = units;

        LayoutCards(size, units, isPortrait);
        LayoutCharacter(units);
        LayoutInventory(units);
    }

    private void LayoutCards(Vector2 size, float units, bool portrait)
    {
        viewport.gameObject.SetActive(true);
        foreach (var placement in placements)
            if (placement.Rect && placement.Rect.parent != content)
                placement.Rect.SetParent(content, false);

        float pad = (portrait ? MobileDesignTokens.CardPadding : 10) * units;
        float gap = (portrait ? MobileDesignTokens.CardGap : 10) * units;
        float y = pad;
        // Both columns scroll together on a short screen. The stats and Auto
        // Select button then keep their natural height instead of being crushed.
        float columnInset = portrait ? pad : (size.x + gap) * .5f;

        if (previewSection && previewSection != statsSection)
        {
            float h = Mathf.Clamp(size.y * 0.28f, 180 * units, 260 * units);
            Place(previewSection, y, h, pad);
            y += h + gap;
        }
        if (gearSection && gearSection != previewSection && gearSection != statsSection)
        {
            float h = 96 * units;
            Place(gearSection, y, h, pad);
            y += h + gap;
        }
        if (statsSection)
        {
            float h = (statsSection == previewSection ? 332f : 170f) * units;
            Place(statsSection, y, h, pad);
            statsSection.offsetMax = new Vector2(-columnInset, -y);
            y += h + gap;
        }
        if (inventorySection)
        {
            float h = portrait ? Mathf.Max(382 * units, size.y * 0.52f) : 388 * units;
            if (!portrait) y = pad;
            Place(inventorySection, y, h, pad);
            inventorySection.offsetMin = new Vector2(columnInset, -y - h);
            y += h + pad;
        }
        content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y);
    }

    void PlaceControl(Transform control, float x, float y, float width, float height)
    {
        if (!control) return;
        var rect = (RectTransform)control;
        if (!controls.ContainsKey(rect)) controls.Add(rect, new Placement(rect));
        MobilePopupLayout.Place(rect, x * lastUnits, y * lastUnits, width * lastUnits, height * lastUnits);
    }

    void Label(TMP_Text label, float size, float minimum)
    {
        if (!label) return;
        MobileDesignTokens.EnlargeText(label, size * lastUnits, fonts);
        label.fontSizeMin = minimum * lastUnits;
        label.fontSizeMax = size * lastUnits;
    }

    private void LayoutCharacter(float units)
    {
        if (!previewSection || statsSection != previewSection || !stats) return;
        float w = previewSection.rect.width / units;
        var heading = previewSection.Find("Title");
        var shop = previewSection.Find("ShopLauncher");
        MobileTheme.Surface(previewSection.GetComponent<Image>(), 24 * units, Color.white);
        MobileTheme.Lift(previewSection.GetComponent<Image>(), 3 * units);
        MobileTheme.Pill(shop.GetComponent<Image>(), 48 * units, MobileTheme.Action);
        PlaceControl(heading, 14, 6, w - 122, 48);
        PlaceControl(shop, w - 98, 6, 90, 48);
        Label(heading.GetComponent<TMP_Text>(), 19, 14);
        Label(shop.GetComponentInChildren<TMP_Text>(true), 16, 14);
        PlaceControl(previewSection.Find("CatPreview"), 10, 59, w - 20, 102);
        PlaceControl(previewSection.Find("LiveCat"), 10, 59, w - 20, 102);
        var gear = previewSection.Find("EquippedGear");
        // EquipmentPageUI centers its three square slots inside this strip.
        // Leave an independent area to the right for the power total.
        PlaceControl(gear, 10, 168, 162, 48);
        for (int i = 0; i < 3; i++)
        {
            var slot = gear.Find("Slot" + i);
            var face = slot.GetComponent<Image>();
            MobileTheme.Circle(face, face.color, true);
        }
        var sets = previewSection.Find("SetBonuses");
        PlaceControl(sets, 8, 217, w - 16, 19);
        Label(sets.GetComponent<TMP_Text>(), 14, 11);
        PlaceControl(stats.transform, 12, 235, w - 24, 89);
        for (int i = 0; i < stats.values.Length; i++)
            PlaceControl(stats.values[i].transform.parent.parent, 0, i * 22, w - 24, 22);
        foreach (var label in stats.GetComponentsInChildren<TMP_Text>(true))
            Label(label, 14, 11);
        var power = stats.totalPower.transform.parent;
        float badgeWidth = Mathf.Clamp(w - 196, 72, 138);
        PlaceControl(power, w - 24 - badgeWidth, -62, badgeWidth, 38);
        MobileTheme.Pill(power.GetComponent<Image>(), 38 * units, MobileTheme.Mist);
        Label(stats.totalPower, 18, 13);
    }

    private void LayoutInventory(float units)
    {
        if (!inventory || !inventorySection) return;
        float w = inventorySection.rect.width / units, h = inventorySection.rect.height / units;
        PlaceControl(inventorySection.Find("TabMenu"), 0, 0, w, 50);
        MobileTheme.Pill(inventorySection.Find("TabMenu").GetComponent<Image>(), 50 * units, Color.white);
        foreach (var filter in inventory.filters)
        {
            var rect = (RectTransform)filter.transform;
            if (!controls.ContainsKey(rect)) controls.Add(rect, new Placement(rect));
            rect.offsetMin = Vector2.one * (4 * units);
            rect.offsetMax = -rect.offsetMin;
            MobileTheme.Pill(filter.image, 42 * units, filter.image.color);
            MobileDesignTokens.MinimumHitArea(filter.image, 48 * units, 3 * units);
        }
        MobileTheme.Surface(inventorySection.Find("Inventory").GetComponent<Image>(), 22 * units, Color.white);
        MobileTheme.Pill(inventory.autoSelect.image, 50 * units, MobileTheme.Action);
        MobileTheme.Pill(inventory.emptyAction.image, 52 * units, MobileTheme.Action);
        PlaceControl(inventorySection.Find("Inventory"), 0, 56, w, h - 114);
        PlaceControl(inventorySection.Find("Bottom"), 0, h - 50, w, 50);
        PlaceControl(inventory.autoSelect.transform, w - 144, 0, 144, 50);
        PlaceControl(inventory.notice.transform, 0, 0, w - 150, 50);
        PlaceControl(inventory.autoSelectFeedback.transform, 0, 0, w - 150, 50);
        Label(inventory.notice, 14, 11);
        Label(inventory.autoSelect.GetComponentInChildren<TMP_Text>(true), 16, 13);
        PlaceControl(inventory.emptyState.transform, 10, (h - 114) / 2 - 90, w - 20, 180);
        PlaceControl(inventory.emptyIcon.transform, (w - 140) / 2, 0, 120, 84);
        PlaceControl(inventory.emptyHeading.transform, 0, 84, w - 20, 32);
        PlaceControl(inventory.emptyAction.transform, (w - 220) / 2, 124, 200, 52);
        Label(inventory.emptyActionLabel, 16, 14);
        Label(inventory.emptyHeading, 16, 13);
    }

    private void Switch(bool enabled)
    {
        mobileActive = enabled;
        lastWidth = -1;
        if (enabled) return;

        queuedWeapon = null;
        if (weaponPreview) weaponPreview.StopPreview();
        portraitScroll.StopMovement();
        placements.Sort((a, b) => a.Index.CompareTo(b.Index));
        foreach (var placement in placements)
            placement.Restore();
        foreach (var control in controls.Values)
            control.Restore();
        controls.Clear();
        MobileDesignTokens.RestoreTextStyles(fonts);
        viewport.gameObject.SetActive(false);
    }

    private static void Place(RectTransform rect, float top, float height, float inset)
    {
        rect.anchorMin = Vector2.up;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(inset, -top - height);
        rect.offsetMax = new Vector2(-inset, -top);
    }
}
