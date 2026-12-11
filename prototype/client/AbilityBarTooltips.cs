using HarmonyLib;
using ProjectM;
using ProjectM.UI;
using Stunlock.Core;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace ClassV1.Input;

// Both the main weapon row and extra bar show instances of this stock tooltip.
[HarmonyPatch(typeof(AbilityTooltip), nameof(AbilityTooltip.SetTooltip))]
internal static class JavelinTooltip
{
    private const string Prefix = "\n\nManual Recall [";

    [HarmonyPostfix]
    private static void AddRecall(AbilityTooltip __instance, PrefabGUID __1, bool __result)
    {
        if (!__result || __1.GuidHash is not ((int)ExtraSkill.Javelin or ExtraSkills.JavelinDash) ||
            !CombatHotbar.InCombat || CombatHotbar.CurrentWorld == null || __instance.Desc == null) return;
        string text = __instance.Desc.GetText();
        if (string.IsNullOrEmpty(text)) return;
        string hint = Prefix + StrikeBindingMenu.Display(ProbeInput.Key(ClassSlot.JavelinRecall)) +
            "]: Call the planted javelin back early. Press Javelin again to dash to it.";
        if (text.EndsWith(hint, System.StringComparison.Ordinal)) return;
        int previous = text.LastIndexOf(Prefix, System.StringComparison.Ordinal);
        __instance.Desc.ForceSet((previous < 0 ? text : text[..previous]) + hint);
    }
}

// A separate instance of the stock tooltip keeps the bottom bar's own hover state intact.
internal sealed class AbilityBarTooltips
{
    private AbilityTooltip? view;
    private RectTransform? hovered;
    private int displayed;
    private double retryAt;

    internal void Listen(RectTransform tile)
    {
        var trigger = tile.gameObject.AddComponent<EventTrigger>();
        void On(EventTriggerType type, System.Action action)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener((UnityAction<BaseEventData>)(_ => action()));
            trigger.triggers.Add(entry);
        }
        On(EventTriggerType.PointerEnter, () => { Hide(); hovered = tile; });
        On(EventTriggerType.PointerExit, () => { if (hovered == tile) Hide(); });
    }

    internal void Paint(World world, BottomBarParent bar, RectTransform tile, int group, WeaponClass definition, ClassSlot slot)
    {
        if (hovered != tile) return;
        if (group == 0 || !Application.isFocused || Cursor.lockState == CursorLockMode.Locked)
        {
            Hide();
            return;
        }
        if (view == null)
        {
            var data = world.GetExistingSystemManaged<GameDataSystem>();
            var original = bar.AbilityTooltip;
            if (original == null || data == null) return;
            view = Object.Instantiate(original, original.transform.parent, false);
            view.name = "CLASSv1 ability tooltip";
            var canvasGroup = view.GetComponent<CanvasGroup>() ?? view.gameObject.AddComponent<CanvasGroup>();
            canvasGroup.blocksRaycasts = false;
            canvasGroup.interactable = false;
            view.InitializeTooltip(world.EntityManager, data);
        }
        if (displayed == group || Time.realtimeSinceStartupAsDouble < retryAt) return;
        bool extendLeft = UnityEngine.Input.mousePosition.x > Screen.width * .5f;
        var rect = tile.rect;
        var point = tile.TransformPoint(new Vector3(extendLeft ? rect.xMin : rect.xMax, rect.yMax + 3));
        var pivot = extendLeft ? AbilityTooltip.TooltipPivot.BottomRight : AbilityTooltip.TooltipPivot.BottomLeft;
        view.gameObject.SetActive(true);
        if (view.SetTooltip(point, new PrefabGUID(group), pivot, default, false))
        {
            string source = slot is ClassSlot.WeaponSkill5 or ClassSlot.WeaponSkill6 ? definition.Third : definition.Secondary;
            HudTooltipDetails.Track(view, new PrefabGUID(group),
                $"{definition.Title} · {slot.Label()} ({source})");
            displayed = group;
            ProbeInput.Events.LogInfo($"Showing native tooltip for extra ability {group}.");
        }
        else
        {
            view.gameObject.SetActive(false);
            retryAt = Time.realtimeSinceStartupAsDouble + 2;
        }
    }

    private void Hide()
    {
        if (view != null)
        {
            HudTooltipDetails.Forget(view);
            view.DisableTooltip();
            view.gameObject.SetActive(false);
        }
        hovered = null;
        displayed = 0;
        retryAt = 0;
    }

    internal void Clear()
    {
        Hide();
        if (view != null) Object.Destroy(view.gameObject);
        view = null;
    }
}
