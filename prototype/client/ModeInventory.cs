using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using ProjectM;
using ProjectM.UI;
using Stunlock.Localization;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class ModeInventory
{
    private static RectTransform? grid, root, picker;
    private static GameObject? draggedTile;
    private static RectTransform? dragIcon;
    private static int dragSlot = -1, dragItem;
    private static Vector2 originalPosition, rowOffset;
    private static Vector3 originalScale;
    private static float side, left, right, bottom;
    private static readonly Image?[] icons = new Image?[CombatHotbar.Count];
    private static readonly TextMeshProUGUI?[] counts = new TextMeshProUGUI?[CombatHotbar.Count];
    private static TextMeshProUGUI? detailsLabel;
    private static int paintedRevision = -1;
    private static double retryArtAt = double.PositiveInfinity;
#if CLASSV1_DEV
    private static double openedAt;
#endif
    private const float Scale = .60f;
    internal static bool Manipulating => draggedTile != null || picker != null;

    internal static void Tick(InventorySubMenu? menu)
    {
        var layout = menu != null && menu.gameObject.activeInHierarchy ? menu.ActionSlotsParent : null;
        if (layout == null || !layout.gameObject.activeInHierarchy)
        {
            if (grid != null || root != null) Clear();
            return;
        }
        var parent = layout.GetComponent<RectTransform>();
        if (grid != parent || root == null)
        {
            Clear();
            if (!Build(parent, layout)) return;
        }
        grid!.anchoredPosition = originalPosition + rowOffset;
        string details = AdvancedTooltipInput.Expanded ? "Details On" : "Details Off";
        if (detailsLabel != null && detailsLabel.text != details) detailsLabel.text = details;
        if (paintedRevision == CombatHotbar.Revision && Time.realtimeSinceStartupAsDouble < retryArtAt) return;
        retryArtAt = double.PositiveInfinity;
        paintedRevision = CombatHotbar.Revision;
        for (int i = 0; i < CombatHotbar.Count; i++)
        {
            var row = CombatHotbar.Read(i);
            int id = row.ItemType.GuidHash;
            var art = CombatHotbar.Art(CombatHotbar.CurrentWorld!, id);
            var image = icons[i]!;
            image.sprite = art?.Icon;
            image.enabled = image.sprite != null;
            if (row.Amount > 0 && !image.enabled) retryArtAt = Time.realtimeSinceStartupAsDouble + 1;
            counts[i]!.text = row.Amount > 0 ? row.Amount.ToString() : "";
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(InventorySubMenu), nameof(InventorySubMenu._OnDisabled))]
    private static void CloseMenu(InventorySubMenu __instance)
    {
        if (grid != null && __instance.ActionSlotsParent != null && __instance.ActionSlotsParent.transform == grid)
        {
#if CLASSV1_DEV
            ProbeInput.Events.LogInfo($"Equipment inventory closed after {Time.realtimeSinceStartupAsDouble - openedAt:0.0}s.");
#endif
            Clear();
        }
    }

    private static bool Build(RectTransform parent, GridLayoutGroup layout)
    {
        var stock = parent.GetComponentsInChildren<ItemGridSelectionEntry>(false);
        var centers = new List<Vector2>(CombatHotbar.Count);
        for (int i = 0; i < stock.Length && centers.Count < CombatHotbar.Count; i++)
        {
            var rect = stock[i].GetComponent<RectTransform>();
            centers.Add(parent.InverseTransformPoint(rect.TransformPoint(rect.rect.center)));
            if (i == 0) side = Mathf.Abs(parent.InverseTransformPoint(rect.TransformPoint(rect.rect.max)).y - centers[0].y) * 2;
        }
        centers.Sort((a, b) => a.x.CompareTo(b.x));
        if (centers.Count != CombatHotbar.Count || side <= 0 || centers[^1].x - centers[0].x < side * 5)
        {
            // The native grid can populate/recycle its entry objects after opening.
            side = layout.cellSize.y;
            if (side <= 0 || parent.rect.width < side * 5) return false;
            centers.Clear();
            float pitch = (parent.rect.width - layout.padding.horizontal) / CombatHotbar.Count;
            for (int i = 0; i < CombatHotbar.Count; i++)
                centers.Add(new(parent.rect.xMin + layout.padding.left + pitch * (i + .5f), parent.rect.center.y));
        }
        grid = parent;
        originalScale = parent.localScale;
        originalPosition = parent.anchoredPosition;
        float x0 = centers[0].x - side * .5f, x1 = centers[^1].x + side * .5f;
        float y = centers[0].y;
        // Scale around the midpoint of the native columns, including their center divider.
        float middle = (x0 + x1) * .5f;
        rowOffset = Vector2.Scale(originalScale, new Vector2(middle * (1 - Scale), y * (1 - Scale) + side * .32f));
        parent.localScale = new(originalScale.x * Scale, originalScale.y * Scale, originalScale.z);
        parent.anchoredPosition = originalPosition + rowOffset;
        root = CooldownHud.Child("CLASSv1 inventory bars", parent, parent.pivot, parent.pivot, Vector2.zero, Vector2.zero);
        root.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        float second = y - side * 1.07f;
        float halfWidth = (x1 - x0) / (2 * Scale);
        left = middle - halfWidth;
        right = middle + halfWidth;
        bottom = second - side * .55f;
        Caption(root, "Harvest Mode", left, x0 - 8, y);
        Caption(root, "Combat Mode", left, x0 - 8, second);
        var details = Box(root, "Advanced tooltip details", (x1 + right) / 2, y, right - x1 - 12, side - 4);
        StyleButton(details);
        detailsLabel = CooldownHud.Label(details, "Label", "Details Off", 20);
        ClassWeaponBadge.On(details, EventTriggerType.PointerClick, _ => AdvancedTooltipInput.Toggle());
        for (int i = 0; i < CombatHotbar.Count; i++)
        {
            int slot = i;
            var tile = Box(root, $"Combat slot {i + 1}", centers[i].x, second, side - 2, side - 2);
            StyleButton(tile);
            CombatItemTooltip.Register(tile, slot, true);
            var face = CooldownHud.Child("Item", tile, Vector2.zero, Vector2.one, new(3, 3), new(-3, -3));
            icons[i] = CooldownHud.Picture(face, Color.white);
            icons[i]!.preserveAspect = true;
            var number = CooldownHud.Label(tile, "Slot", (i + 1).ToString(), 16);
            number.alignment = TextAlignmentOptions.BottomLeft;
            counts[i] = CooldownHud.Label(tile, "Quantity", "", 16);
            counts[i]!.alignment = TextAlignmentOptions.TopRight;
            ClassWeaponBadge.On(tile, EventTriggerType.Drop, e => Drop(slot, e));
            ClassWeaponBadge.On(tile, EventTriggerType.BeginDrag, e => BeginReturn(tile, slot, e));
            ClassWeaponBadge.On(tile, EventTriggerType.Drag, e => PositionDragIcon(e.TryCast<PointerEventData>()));
            ClassWeaponBadge.On(tile, EventTriggerType.EndDrag, e => FinishReturn(e.TryCast<PointerEventData>()));
            ClassWeaponBadge.On(tile, EventTriggerType.PointerClick, e =>
            {
                var pointer = e.TryCast<PointerEventData>();
                if (pointer == null || pointer.dragging) return;
                if (pointer?.button == PointerEventData.InputButton.Right) { CombatHotbar.Assign(slot, -1); ClosePicker(); }
                else if (pointer?.button == PointerEventData.InputButton.Left) Choose(slot);
            });
        }
#if CLASSV1_DEV
        openedAt = Time.realtimeSinceStartupAsDouble;
        ProbeInput.Events.LogInfo($"Equipment inventory shows Harvest and Combat rows, eight slots each (native entries={stock.Length}).");
#endif
        return true;
    }

    private static RectTransform Box(RectTransform parent, string name, float x, float y, float width, float height) =>
        CooldownHud.Child(name, parent, parent.pivot, parent.pivot, new(x - width / 2, y - height / 2), new(x + width / 2, y + height / 2));

    private static void StyleButton(RectTransform tile)
    {
        CooldownHud.Picture(tile, new Color32(113, 124, 137, 255)).raycastTarget = true;
        var bg = CooldownHud.Child("Background", tile, Vector2.zero, Vector2.one, new(2, 2), new(-2, -2));
        CooldownHud.Picture(bg, new Color32(17, 23, 30, 255));
    }

    private static void Caption(RectTransform parent, string title, float lo, float hi, float y)
    {
        var caption = Box(parent, title, (lo + hi) / 2, y, hi - lo, side);
        CooldownHud.Label(caption, "Label", title, 24).alignment = TextAlignmentOptions.MidlineRight;
    }

    internal static void Drop(int slot, BaseEventData data)
    {
        var pointer = data.TryCast<PointerEventData>();
        if (pointer?.button != PointerEventData.InputButton.Left || pointer.pointerDrag == null || grid == null) return;
        var source = pointer.pointerDrag.GetComponentInParent<ItemGridSelectionEntry>();
        var menu = CombatHotbar.CurrentWorld?.GetExistingSystemManaged<InventoryMenuMapper>()?._InventorySubMenu;
        if (source == null || menu == null || !menu.gameObject.activeInHierarchy) return;
        var backpackGrid = menu.InventorySelectionGroup?._Parent;
        if (!source.transform.IsChildOf(grid) && (backpackGrid == null || !source.transform.IsChildOf(backpackGrid.transform))) return;

        // The game includes the backpack offset in SlotIndex, even when the first visible cell is slot nine.
        var payload = StunDragData.Data;
        if (payload == null || IL2CPP.il2cpp_object_get_class(payload.Pointer) != Il2CppClassPointerStore<InventoryDragData>.NativeClassPtr)
        {
            ProbeInput.Events.LogInfo($"Combat slot {slot + 1}: no active inventory drag.");
            return;
        }
        var drag = payload.Unbox<InventoryDragData>();
        StunDragData.ClearData();
        if (drag.SlotIndex < 0 || drag.ItemId.GuidHash == 0 ||
            !CombatHotbar.Assign(slot, drag.SlotIndex, drag.ItemId))
        {
            ProbeInput.Events.LogInfo($"Combat slot {slot + 1}: rejected drop from inventory slot {drag.SlotIndex}, item={drag.ItemId.GuidHash}.");
            return;
        }
        ClosePicker();
        paintedRevision = -1;
    }

    private static void Choose(int slot)
    {
        ClosePicker();
        if (root == null) return;
        if (!CombatHotbar.Bag(out var bag))
        {
            ProbeInput.Events.LogWarning("Combat item picker: the local inventory is not available.");
            return;
        }
        var available = new List<int>();
        for (int i = 0; i < bag.Length; i++)
            if (bag[i].Amount > 0 && CombatHotbar.Allowed(bag[i].ItemType, out _)) available.Add(i);
        ProbeInput.Events.LogInfo($"Combat item picker: slot={slot + 1} eligible stacks={available.Count}.");
        float width = right - left;
        float pitch = (width - 16) / 8, head = 48;
        float height = head + Mathf.Max(1, (available.Count + 7) / 8) * pitch + 12;
        // A sibling of the grid stays above the backpack's own pointer targets.
        var overlayHost = grid!.parent.GetComponentInParent<Canvas>().GetComponent<RectTransform>();
        picker = Box(overlayHost, "Move stack to Combat", 0, 0, width, height);
        var from = overlayHost.InverseTransformPoint(root.TransformPoint(new Vector3((left + right) / 2, bottom, 0)));
        var unit = overlayHost.InverseTransformVector(root.TransformVector(Vector3.right)).magnitude;
        picker.localScale = new(unit, unit, 1);
        picker.localPosition = new(from.x, from.y - height * unit / 2, 0);
        picker.SetAsLastSibling();
        CooldownHud.Picture(picker, new Color32(13, 19, 26, 252)).raycastTarget = true;
        float top = height / 2;
        string prompt = available.Count == 0 ? "No non-weapon items in your bag" : $"Choose an item for Combat slot {slot + 1}";
        var title = Box(picker, "Selected item", -95, top - head / 2, width - 200, head);
        var label = CooldownHud.Label(title, "Name", prompt, 22);
        Button("Return", width / 2 - 143, () => { CombatHotbar.Assign(slot, -1); ClosePicker(); });
        Button("Close", width / 2 - 50, ClosePicker);
        for (int j = 0; j < available.Count; j++)
        {
            int index = available[j];
            var row = bag[index];
            var art = CombatHotbar.Art(CombatHotbar.CurrentWorld!, row.ItemType.GuidHash);
            var cell = Box(picker, $"Bag slot {index + 1}", -width / 2 + 8 + (j % 8 + .5f) * pitch,
                top - head - (j / 8 + .5f) * pitch, pitch - 5, pitch - 5);
            StyleButton(cell);
            var face = CooldownHud.Child("Icon", cell, Vector2.zero, Vector2.one, new(3, 3), new(-3, -3));
            var image = CooldownHud.Picture(face, Color.white);
            image.sprite = art?.Icon;
            image.enabled = image.sprite != null;
            if (row.Amount > 0 && !image.enabled) retryArtAt = Time.realtimeSinceStartupAsDouble + 1;
            image.preserveAspect = true;
            CooldownHud.Label(cell, "Count", row.Amount.ToString(), 16).alignment = TextAlignmentOptions.TopRight;
            ClassWeaponBadge.On(cell, EventTriggerType.PointerEnter, _ => label.text = art == null ? prompt : Localization.Get(art.Name));
            ClassWeaponBadge.On(cell, EventTriggerType.PointerExit, _ => label.text = prompt);
            ClassWeaponBadge.On(cell, EventTriggerType.PointerClick, _ =>
            {
                CombatHotbar.Assign(slot, index, row.ItemType, row.ItemEntity._Entity);
                ClosePicker();
            });
        }
        void Button(string text, float x, Action click)
        {
            var cell = Box(picker!, text, x, top - head / 2, 84, head - 8);
            StyleButton(cell);
            CooldownHud.Label(cell, "Label", text, 20);
            ClassWeaponBadge.On(cell, EventTriggerType.PointerClick, _ => click());
        }
    }

    private static void BeginReturn(RectTransform tile, int slot, BaseEventData data)
    {
        var pointer = data.TryCast<PointerEventData>();
        var row = CombatHotbar.Read(slot);
        if (pointer?.button != PointerEventData.InputButton.Left || row.Amount <= 0) return;
        CancelReturn();
        pointer.eligibleForClick = false;
        ClosePicker();
        draggedTile = tile.gameObject; dragSlot = slot; dragItem = row.ItemType.GuidHash;
        var canvas = tile.GetComponentInParent<Canvas>().rootCanvas.GetComponent<RectTransform>();
        dragIcon = CooldownHud.Child("Combat stack being dragged", canvas, canvas.pivot, canvas.pivot, new(-21,-21), new(21,21));
        var image = CooldownHud.Picture(dragIcon, new Color(1,1,1,.9f));
        image.sprite = icons[slot]?.sprite; image.preserveAspect = true;
        if (row.Amount > 1) CooldownHud.Label(dragIcon, "Quantity", row.Amount.ToString(), 15).alignment = TextAlignmentOptions.TopRight;
        dragIcon.SetAsLastSibling();
        PositionDragIcon(pointer);
    }

    private static void PositionDragIcon(PointerEventData? pointer)
    {
        if (dragIcon == null || pointer == null) return;
        var parent = dragIcon.parent.GetComponent<RectTransform>();
        var canvas = parent.GetComponent<Canvas>();
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pointer.position, camera, out var position))
            dragIcon.localPosition = position;
    }

    private static int Destination(GridSelectionGroup<ItemGridSelectionEntry, ItemGridSelectionEntry.Data>? group,
        ItemGridSelectionEntry? receiver, PointerEventData pointer, int offset)
    {
        if (group == null || group._Parent == null || !group._Parent.gameObject.activeInHierarchy) return -1;
        var canvas = group._Parent.GetComponentInParent<Canvas>();
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        // Read the instantiated slot views. Inventory entry data can be recycled
        // between updates, including on empty cells, while the views stay in order.
        var views = group._EntryGroup?.EntryCache?.Elements;
        if (views != null)
            for (int i = 0; i < views.Count; i++)
            {
                var entry = views[i];
                if (Hit(entry)) return offset + i;
            }
        // A freshly rebuilt menu may have laid out its cells before publishing the pool.
        var children = group._Parent.GetComponentsInChildren<ItemGridSelectionEntry>(false);
        for (int i = 0; i < children.Length; i++)
            if (Hit(children[i])) return offset + i;
        return -1;

        bool Hit(ItemGridSelectionEntry? entry)
        {
            return entry != null && entry.gameObject.activeInHierarchy && (entry == receiver ||
                RectTransformUtility.RectangleContainsScreenPoint(entry.GetComponent<RectTransform>(), pointer.position, camera));
        }
    }

    private static void FinishReturn(PointerEventData? pointer, ItemGridSelectionEntry? receiver = null)
    {
        if (draggedTile == null || pointer == null) return;
        try
        {
            var menu = CombatHotbar.CurrentWorld?.GetExistingSystemManaged<InventoryMenuMapper>()?._InventorySubMenu;
            if (menu == null || !menu.gameObject.activeInHierarchy) return;
            int dest = Destination(menu.InventorySelectionGroup, receiver, pointer, CombatHotbar.Count);
            if (dest < 0) dest = Destination(menu.ActionSlotSelectionGroup, receiver, pointer, 0);
            if (dest >= 0 && CombatHotbar.Bag(out var bag) && dest < bag.Length &&
                CombatHotbar.Read(dragSlot).ItemType.GuidHash == dragItem && CombatHotbar.Withdraw(dragSlot, dest))
                ProbeInput.Events.LogInfo($"Combat return requested from slot {dragSlot + 1} to inventory index {dest}.");
        }
        finally { CancelReturn(); }
    }

    private static void CancelReturn()
    {
        if (dragIcon != null) { dragIcon.gameObject.SetActive(false); Object.Destroy(dragIcon.gameObject); }
        dragIcon = null; draggedTile = null; dragSlot = -1; dragItem = 0;
    }

    // Handle our own payload at the native receiving cell. EndDrag covers cells
    // that have no drop handler, and clearing the gesture prevents a second move.
    [HarmonyPrefix, HarmonyPatch(typeof(GridSelectionEntry), nameof(GridSelectionEntry.OnDrop))]
    private static bool NativeDrop(GridSelectionEntry __instance, PointerEventData __0)
    {
        if (draggedTile == null || __0.pointerDrag != draggedTile) return true;
        FinishReturn(__0, __instance.TryCast<ItemGridSelectionEntry>());
        return false;
    }

    private static void ClosePicker()
    {
        if (picker != null) { picker.gameObject.SetActive(false); Object.Destroy(picker.gameObject); }
        picker = null;
    }

    internal static void Clear()
    {
        ClosePicker();
        if (grid != null) { grid.localScale = originalScale; grid.anchoredPosition = originalPosition; }
        if (root != null) { root.gameObject.SetActive(false); Object.Destroy(root.gameObject); }
        grid = root = null;
        CancelReturn();
        detailsLabel = null;
        paintedRevision = -1;
        Array.Clear(icons, 0, icons.Length);
        Array.Clear(counts, 0, counts.Length);
    }
}
