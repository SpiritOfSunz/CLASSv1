using ProjectM;
using ProjectM.UI;
using Stunlock.Localization;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ClassV1.Input;

internal sealed class ClassWeaponBadge
{
    private RectTransform? tile;
    private Image? icon;
    private FakeTooltip? tooltip;
    private bool expanded, pointerInside;
    private int itemId, displayed;
    private ManagedItemData? item;

    internal static void On(RectTransform rect, EventTriggerType kind, System.Action<BaseEventData> action)
    {
        var trigger = rect.GetComponent<EventTrigger>() ?? rect.gameObject.AddComponent<EventTrigger>();
        var entry = new EventTrigger.Entry { eventID = kind };
        entry.callback.AddListener((UnityAction<BaseEventData>)(e => action(e)));
        trigger.triggers.Add(entry);
    }

    internal void Paint(World world, BottomBarParent bar, RectTransform panel, int id)
    {
        if (id == 0) { if (tile != null) Clear(); return; }
        var definition = WeaponClasses.ForItem(world, new(id));
        if (definition == null) { Clear(); return; }
        if (tile == null)
        {
            tile = CooldownHud.Child("CLASSv1 selected class weapon", panel, new(.5f, 1), new(.5f, 1), new(-21, 3), new(21, 45));
            var border = CooldownHud.Picture(tile, new Color32(117, 128, 140, 255));
            border.raycastTarget = true;
            On(tile, EventTriggerType.PointerEnter, _ => pointerInside = true);
            On(tile, EventTriggerType.PointerExit, _ => { pointerInside = false; Hide(); });
            var inside = CooldownHud.Child("Background", tile, Vector2.zero, Vector2.one, new(2, 2), new(-2, -2));
            CooldownHud.Picture(inside, new Color32(18, 24, 30, 250));
            var face = CooldownHud.Child("Equipped weapon", inside, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            icon = CooldownHud.Picture(face, Color.white);
            icon.preserveAspect = true;
        }
        if (itemId != id || item == null)
        {
            item = CombatHotbar.Art(world, id);
            icon!.sprite = item?.Icon;
            icon.enabled = icon.sprite != null;
            itemId = id;
        }
        bool hovered = pointerInside && Application.isFocused && Cursor.lockState != CursorLockMode.Locked;
        if (!hovered || item == null) { Hide(); return; }
        var input = world.GetExistingSystemManaged<InputActionSystem>();
        bool details = AdvancedTooltipInput.Expanded;
        if (tooltip != null && displayed == id && expanded == details) return;
        if (tooltip == null)
        {
            if (bar.FakeTooltip == null) return;
            tooltip = Object.Instantiate(bar.FakeTooltip, bar.FakeTooltip.transform.parent, false);
            tooltip.name = "CLASSv1 class tooltip";
            var group = tooltip.GetComponent<CanvasGroup>() ?? tooltip.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            tooltip.InitializeTooltip(world.GetExistingSystemManaged<GameDataSystem>(), AdditionalTooltipSetting.RIGHT);
        }
        var key = input?.GetBindingGlyphsAsInlineString(ButtonInputAction.AdvancedTooltip, false, false);
        var description = details
            ? $"<color=#C4C6CF>Class skills</color>\nSecondary · {definition.Kit.Secondary.Name()} ({definition.Secondary})\nWeapon Skills 3–4 · {definition.Kit.Sub1Q.Name()} / {definition.Kit.Sub1E.Name()}\nWeapon Skills 5–6 ({definition.Third}) · {definition.Kit.Sub2Q.Name()} / {definition.Kit.Sub2E.Name()}\nReturn to Harvest Mode to change your class weapon."
            : $"Your class weapon is locked in Combat Mode.\nTap or hold {(!string.IsNullOrEmpty(key) ? key : "the advanced tooltip key")} for class skills.";
        if (displayed == id) tooltip.DisableTooltip();
        tooltip.gameObject.SetActive(true);
        if (tooltip.SetTooltip(tile.TransformPoint(new Vector3(tile.rect.xMax + 5, tile.rect.yMax, 0)),
            definition.Title, "Equipped: " + Localization.Get(item.Name), description, item.Icon))
        {
            displayed = id; expanded = details;
            LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip.GetComponent<RectTransform>());
            ProbeInput.Events.LogInfo($"Class weapon tooltip displayed: {(details ? "expanded" : "standard")}.");
        }
    }
    private void Hide()
    {
        if (displayed != 0 && tooltip != null) { tooltip.DisableTooltip(); tooltip.gameObject.SetActive(false); }
        displayed = 0;
    }
    internal void Clear()
    {
        Hide();
        if (tooltip != null) Object.Destroy(tooltip.gameObject);
        if (tile != null) Object.Destroy(tile.gameObject);
        pointerInside = false;
        tile = null; icon = null; tooltip = null; item = null; itemId = 0;
    }
}
