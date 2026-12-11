using ProjectM;
using ProjectM.UI;
using Stunlock.Core;
using Stunlock.Localization;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ClassV1.Input;

internal static class CombatItemTooltip
{
    private static RectTransform? hovered, shownAt;
    private static bool inInventory;
    private static int hoveredSlot;
    private static FakeTooltip? view, template;
    private static InventoryBuffer shown;

    internal static void Register(RectTransform tile, int slot, bool inEquipment)
    {
        ClassWeaponBadge.On(tile, UnityEngine.EventSystems.EventTriggerType.PointerEnter, _ =>
        { hovered = tile; hoveredSlot = slot; inInventory = inEquipment; });
        ClassWeaponBadge.On(tile, UnityEngine.EventSystems.EventTriggerType.PointerExit, _ =>
        { if (hovered == tile) { hovered = null; Hide(); } });
    }

    internal static PrefabGUID Observe(World world, BottomBarParent bar, InventorySubMenu? inventory)
    {
        if (hovered == null || !hovered.gameObject.activeInHierarchy || !Application.isFocused ||
            Cursor.lockState == CursorLockMode.Locked || ModeInventory.Manipulating)
        { Hide(); return default; }
        bool open = inventory != null && inventory.gameObject.activeInHierarchy;
        if ((inInventory && !open) || (!inInventory && !CombatHotbar.InCombat)) { Hide(); return default; }
        return Display(world, open ? inventory!.FakeTooltip : bar.FakeTooltip, hovered, hoveredSlot, inInventory);
    }

    private static PrefabGUID Display(World world, FakeTooltip? original, RectTransform tile, int slot, bool inEquipment)
    {
        var item = CombatHotbar.Read(slot);
        if (item.Amount <= 0 || original == null) { Hide(); return default; }
        if (view == null || template != original)
        {
            ClearView();
            template = original;
            // A live inventory tooltip may already own a populated comparison
            // card. Start from the stock prefab when available, not its live state.
            var prefab = original.TooltipPrefab != null ? original.TooltipPrefab : original;
            view = Object.Instantiate(prefab, original.transform.parent, false);
            view.gameObject.SetActive(false);
            if (original.ClampWithinRect != null) view.ClampWithinRect = original.ClampWithinRect;
            view.UseAdditionalTooltip = false;
            // Unity remaps child references when a populated template is cloned.
            // Only touch child cards on our copy, never a stock HUD sibling.
            foreach (var secondary in view.GetComponentsInChildren<FakeTooltip>(true))
                if (secondary != view) secondary.gameObject.SetActive(false);
            view._AdditionalTooltip = null;
            view.name = "CLASSv1 Combat item tooltip";
            var group = view.GetComponent<CanvasGroup>() ?? view.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            view.InitializeTooltip(world.GetExistingSystemManaged<GameDataSystem>(), AdditionalTooltipSetting.RIGHT);
        }
        if (shownAt == tile && shown.ItemType == item.ItemType && shown.Amount == item.Amount &&
            shown.ItemEntity._Entity == item.ItemEntity._Entity) return item.ItemType;
        Hide();
        var art = CombatHotbar.Art(world, item.ItemType.GuidHash);
        if (art == null) return item.ItemType;
        string description = "";
        var em = world.EntityManager;
        var source = item.ItemEntity._Entity;
        if (!em.Exists(source))
            world.GetExistingSystemManaged<PrefabCollectionSystem>()._PrefabLookupMap.TryGetValue(item.ItemType, out source);
        if (em.Exists(source))
        {
            try { description = art.Description.Build(em, source).ToString(); }
            catch (System.Exception error) { ProbeInput.Events.LogDebug($"Item {item.ItemType.GuidHash} has no renderable description: {error.Message}"); }
        }
        if (inEquipment) description += (string.IsNullOrEmpty(description) ? "" : "\n\n") + "Drag to your backpack or right-click to return.";
        var point = tile.TransformPoint(new Vector3(tile.rect.xMax + 4, tile.rect.yMax));
        var visibility = view!.GetComponent<CanvasGroup>();
        visibility.alpha = 0;
        view.gameObject.SetActive(true);
        view.transform.SetAsLastSibling();
        if (view.SetTooltip(point, Localization.Get(art.Name), $"Quantity: {item.Amount}", description, art.Icon))
        {
            shownAt = tile; shown = item;
            LayoutRebuilder.ForceRebuildLayoutImmediate(view.GetComponent<RectTransform>());
            visibility.alpha = 1;
            ProbeInput.Events.LogInfo($"Combat item tooltip shown for slot {slot + 1}, item {item.ItemType.GuidHash}.");
        }
        else view.gameObject.SetActive(false);
        return item.ItemType;
    }

    internal static void Hide()
    {
        if (view != null && view.gameObject.activeSelf) { view.DisableTooltip(); view.gameObject.SetActive(false); }
        shownAt = null; shown = default;
    }

    private static void ClearView()
    {
        Hide();
        if (view != null) Object.Destroy(view.gameObject);
        view = template = null;
    }

    internal static void Clear()
    {
        ClearView();
        hovered = null;
    }
}
