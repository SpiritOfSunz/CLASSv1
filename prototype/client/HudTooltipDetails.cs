using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using ProjectM;
using ProjectM.UI;
using Stunlock.Core;
using Stunlock.Localization;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

// Render extended information on its own non-interactive panel. The game's hover
// controls keep ownership of their native tooltip size, text and lifetime.
[HarmonyPatch]
internal static class HudTooltipDetails
{
    private static Component? borrowedView;
    private static PrefabGUID borrowedId;
    private static string? borrowedSource;
    private static RectTransform? card;
    private static bool inventoryOpen;
    private static TextMeshProUGUI? body;
    private static Component? nativeHover;

    [HarmonyPostfix, HarmonyPatch(typeof(GridSelectionEntry), nameof(GridSelectionEntry.OnPointerEnter))]
    private static void GridEnter(GridSelectionEntry __instance) => nativeHover = __instance.TryCast<ItemGridSelectionEntry>();
    [HarmonyPostfix, HarmonyPatch(typeof(AbilityBarEntry), nameof(AbilityBarEntry.OnPointerEnter))]
    private static void AbilityEnter(AbilityBarEntry __instance) => nativeHover = __instance;
    [HarmonyPostfix, HarmonyPatch(typeof(ActionBarEntry), nameof(ActionBarEntry.OnPointerEnter))]
    private static void ItemEnter(ActionBarEntry __instance) => nativeHover = __instance;

    [HarmonyPostfix, HarmonyPatch(typeof(GridSelectionEntry), nameof(GridSelectionEntry.OnPointerExit))]
    private static void GridExit(GridSelectionEntry __instance) => Exit(__instance);
    [HarmonyPostfix, HarmonyPatch(typeof(AbilityBarEntry), nameof(AbilityBarEntry.OnPointerExit))]
    private static void AbilityExit(AbilityBarEntry __instance) => Exit(__instance);
    [HarmonyPostfix, HarmonyPatch(typeof(ActionBarEntry), nameof(ActionBarEntry.OnPointerExit))]
    private static void ItemExit(ActionBarEntry __instance) => Exit(__instance);
    private static void Exit(Component entry) { if (nativeHover == entry) nativeHover = null; }
    private static PrefabGUID shown;
    private static string? shownSource;
    private static bool shownItem;

    internal static void Track(Component view, PrefabGUID id, string source)
    {
        borrowedView = view; borrowedId = id; borrowedSource = source;
    }

    internal static void Forget(Component view)
    {
        if (borrowedView == view) { borrowedView = null; borrowedSource = null; }
    }

    internal static void ObserveNative(BottomBarParent bar, InventorySubMenu? inventory)
    {
        var world = CombatHotbar.CurrentWorld;
        if (!Application.isFocused || world == null) { CombatItemTooltip.Hide(); Hide(); return; }
        var combatItem = CombatItemTooltip.Observe(world, bar, inventory);
        if (!AdvancedTooltipInput.Expanded || ModeInventory.Manipulating) { Hide(); return; }
        if (combatItem.GuidHash == 0 && borrowedView == null && nativeHover == null) { Hide(); return; }
        inventoryOpen = inventory != null && inventory.gameObject.activeInHierarchy;
        var canvas = (inventoryOpen ? inventory!.GetComponentInParent<Canvas>() : bar.GetComponentInParent<Canvas>())?.rootCanvas;
        if (canvas == null || CombatHotbar.CurrentWorld == null) { Hide(); return; }
        if (combatItem.GuidHash != 0) { Show(canvas, combatItem, true); return; }
        if (borrowedView != null && borrowedView.gameObject.activeInHierarchy)
        { Show(canvas, borrowedId, false, borrowedSource); return; }
        if (nativeHover != null && nativeHover.gameObject.activeInHierarchy)
        {
            if (inventoryOpen && nativeHover is ItemGridSelectionEntry cell && cell.IsHovered && cell.EntryId.GuidHash != 0)
            { Show(canvas, cell.EntryId, true); return; }
            if (nativeHover is AbilityBarEntry ability && ability.IsHovered && ability.AbilityId.GuidHash != 0)
            { Show(canvas, ability.AbilityId, false); return; }
            if (!CombatHotbar.InCombat && nativeHover is ActionBarEntry item && item.IsHovered && item.EntryId.GuidHash != 0)
            { Show(canvas, item.EntryId, true); return; }
        }
        Hide();
    }

    private static void Show(Canvas canvas, PrefabGUID id, bool item, string? source = null)
    {
        var parent = canvas.GetComponent<RectTransform>();
        if (card == null || card.parent != parent)
        {
            if (card != null) UnityEngine.Object.Destroy(card.gameObject);
            card = CooldownHud.Child("CLASSv1 advanced tooltip", parent, Vector2.one, Vector2.one, new(-388,-204), new(-18,-40));
            CooldownHud.Picture(card, new Color32(16, 24, 34, 248)).raycastTarget = false;
            var content = CooldownHud.Child("Content", card, Vector2.zero, Vector2.one, new(14, 8), new(-14,-8));
            body = CooldownHud.Label(content, "Details", "", 19);
            body.alignment = TextAlignmentOptions.MidlineLeft;
            body.enableWordWrapping = true;
            shown = default;
        }
        if (!card.gameObject.activeSelf) card.gameObject.SetActive(true);
        // Equipment has its own foreground canvas. In the world HUD, reserve the
        // upper-right corner for the minimap and anchor the card above the action area.
        var anchor = inventoryOpen ? Vector2.one : new Vector2(.45f, 1);
        card.anchorMin = card.anchorMax = anchor;
        float width = Mathf.Min(370, parent.rect.width * .42f);
        float right = inventoryOpen ? -18 : width / 2;
        card.offsetMin = new Vector2(right - width, -204);
        card.offsetMax = new Vector2(right, -40);
        if (shown == id && shownItem == item && shownSource == source) return;
        card.SetAsLastSibling();
        var world = CombatHotbar.CurrentWorld!;
        var art = item ? CombatHotbar.Art(world, id.GuidHash) : null;
        string title = art == null ? "" : Localization.Get(art.Name) + "\n";
        body!.text = title + Describe(world, id, item, source);
        shown = id; shownItem = item; shownSource = source;
        ProbeInput.Events.LogInfo($"Advanced Tooltip shown for {(item ? "item" : "ability")} {id.GuidHash}.");
    }

    private static void Hide()
    {
        if (card != null && card.gameObject.activeSelf) card.gameObject.SetActive(false);
        shown = default;
    }

    internal static void Clear()
    {
        if (card != null) UnityEngine.Object.Destroy(card.gameObject);
        CombatItemTooltip.Clear();
        card = null; body = null; borrowedView = null; borrowedSource = null; nativeHover = null; shown = default;
    }

    private static string Describe(World world, PrefabGUID id, bool forItem, string? source)
    {
        var lines = new List<string>();
        if (source != null) lines.Add(source);
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        var em = world.EntityManager;
        if (prefabs != null && prefabs._PrefabLookupMap.TryGetValue(id, out var prefab) && em.Exists(prefab))
        {
            if (forItem && em.HasComponent<ItemData>(prefab))
            {
                var item = em.GetComponentData<ItemData>(prefab);
                lines.Add($"Item type    {item.ItemType}");
                if (item.MaxAmount > 0) lines.Add($"Base stack limit    {item.MaxAmount}");
                if (em.HasComponent<EquippableData>(prefab))
                    lines.Add($"Equipment slot    {em.GetComponentData<EquippableData>(prefab).EquipmentType}");
            }
            else if (!forItem)
            {
                if (em.HasComponent<AbilityCooldownData>(prefab))
                {
                    float seconds = em.GetComponentData<AbilityCooldownData>(prefab).Cooldown._Value;
                    if (seconds > 0) lines.Add($"Base cooldown    {seconds:0.##} s");
                }
                if (em.HasComponent<AbilityChargesData>(prefab))
                {
                    int charges = em.GetComponentData<AbilityChargesData>(prefab).MaxCharges;
                    if (charges > 0) lines.Add($"Maximum charges    {charges}");
                }
                if (em.HasComponent<AbilityGroupInfo>(prefab))
                {
                    var info = em.GetComponentData<AbilityGroupInfo>(prefab);
                    string? cast = info.InputType switch
                    {
                        AbilityInputCastType.HoldCast => "Hold", AbilityInputCastType.ReleaseCast => "Release",
                        AbilityInputCastType.PressCast => "Press", _ => null
                    };
                    if (cast != null) lines.Add($"Cast input    {cast}");
                    if (info.BehaviorType != AbilityBehaviorType.None) lines.Add($"Ability type    {info.BehaviorType}");
                }
            }
        }
        if (lines.Count == 0) lines.Add("No additional stats reported for this ability or item.");
        return "<color=#C4C6CF>Advanced details</color>\n" + string.Join("\n", lines);
    }

}
