using System;
using System.Globalization;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using TMPro;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

internal static class ClassModeHud
{
    private static IntPtr worldId;
    private static Entity owner;
    private static ClassModeState state;
    private static HudCountdown clock = new();
    private static double nextSync;
    private static Transform? host;
    private static BottomBarParent? bottom;
    private static RectTransform? panel, track, fill;
    private static Image? fillImage;
    private static TextMeshProUGUI? label;
    private static readonly Color CombatText = new Color32(255, 96, 100, 255);
    private static readonly Color CombatCooldownFill = new Color32(208, 210, 212, 255);
    private static readonly Color HarvestCooldownFill = new Color32(93, 55, 76, 255);
    private static readonly HarvestAbilityIndicators indicators = new();
    private static readonly ClassWeaponBadge badge = new();

    internal static BottomBarParent? GameplayHud => bottom;
    internal static WeaponClasses.WeaponAbilities Unlocks(World world, Equipment equipment) =>
        state.SkillUnlocks < 0 ? WeaponClasses.NativeAbilities(world, equipment.WeaponSlot.SlotId) :
        new(1, (state.SkillUnlocks & 1) != 0, (state.SkillUnlocks & 2) != 0);

    internal static int LockedWeapon => state.Combat ? state.Weapon : 0;
    internal static bool InCombat(World world) => world.Pointer == worldId && clock.Synchronized && state.Combat;
    internal static bool InHarvest(World world) => world.Pointer == worldId && clock.Synchronized && !state.Combat;
    internal static WeaponClass? Selected(World world, Equipment equipped) =>
        InCombat(world) && state.Weapon == equipped.WeaponSlot.SlotId.GuidHash && state.Weapon != 0
            ? WeaponClasses.ForItem(world, equipped.WeaponSlot.SlotId) : null;

    internal static void Clear()
    {
        if (worldId == IntPtr.Zero && CombatHotbar.CurrentWorld == null) return;
        indicators.Clear();
        AdvancedTooltipInput.Clear();
        HudTooltipDetails.Clear();
        badge.Clear();
        ModeInventory.Clear();
        CombatHotbar.Clear();
        ClassNameplates.Clear();
        SlasherWeaponVisuals.Clear();
        if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
        panel = track = fill = null;
        fillImage = null;
        label = null;
        bottom = null;
        host = null;
        if (worldId == IntPtr.Zero) return;
        worldId = IntPtr.Zero;
        owner = Entity.Null;
        clock = new();
        state = default;
        ProbeInput.ActiveProfile = null;
        nextSync = 0;
    }

    internal static void Accept(World world, ClassModeState mode, double sent)
    {
        if (world.Pointer != worldId || !ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var who, world) || who != owner) return;
        var now = Time.realtimeSinceStartupAsDouble;
        if (!clock.Accept(new(sent, mode.ReadyAt, ClassModeState.Cooldown), now)) return;
        state = mode;
        nextSync = double.PositiveInfinity;
    }

    internal static void Request(World world, EntityManager em)
    {
        if (world.Pointer != worldId || !clock.Synchronized) return;
        // The server receives an explicit destination, so retries are idempotent.
        ChatHelper.SendChatMessageOfType(em, state.Combat ? ".classmode harvest true" : ".classmode combat true", ChatMessageType.Local, default);
        nextSync = Time.realtimeSinceStartupAsDouble + 2;
    }

    internal static void Tick(World world, Entity character, Transform hud, double now)
    {
        if (worldId != world.Pointer || owner != character || host != hud)
        {
            Clear();
            worldId = world.Pointer;
            owner = character;
            host = hud;
        }
        if (now >= nextSync)
        {
            nextSync = now + 2;
            ChatHelper.SendChatMessageOfType(world.EntityManager, ".classmode status true", ChatMessageType.Local, default);
        }
        if (bottom == null) bottom = hud.GetComponentInChildren<BottomBarParent>();
        if (bottom == null || !clock.Synchronized) { indicators.Clear(); return; }
        var em = world.EntityManager;
        var equipped = em.HasComponent<Equipment>(character) ? em.GetComponentData<Equipment>(character).WeaponSlot.SlotId : default;
        var profileItem = state.Combat ? new Stunlock.Core.PrefabGUID(state.Weapon) : equipped;
        ProbeInput.ActiveProfile = WeaponClasses.ForItem(world, profileItem)?.Title;
        CombatHotbar.Sync(world, character, state.Combat, bottom.ActionBar);
        var inventory = world.GetExistingSystemManaged<InventoryMenuMapper>()?._InventorySubMenu;
        ModeInventory.Tick(inventory);
        HudTooltipDetails.ObserveNative(bottom, inventory);
        indicators.Update(state.Combat ? null : bottom.AbilityBar, now);
        var anchor = bottom.Text_CurrentHealth?.Text?.rectTransform;
        if (anchor == null || !anchor.gameObject.activeInHierarchy) anchor = bottom.BloodOrb?.Rect;
        if (anchor == null) return;
        var parent = bottom.GetComponent<RectTransform>();
        if (parent == null) return;
        if (panel == null || panel.parent != parent)
        {
            if (panel != null) UnityEngine.Object.Destroy(panel.gameObject);
            var center = new Vector2(.5f, .5f);
            panel = CooldownHud.Child("CLASSv1 mode", parent, center, center, new(-98, -12), new(98, 12));
            panel.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            track = CooldownHud.Child("Cooldown", panel, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            CooldownHud.Picture(track, new Color32(21, 24, 30, 225));
            fill = CooldownHud.Child("Remaining", track, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            fillImage = CooldownHud.Picture(fill, HarvestCooldownFill);
            label = CooldownHud.Label(panel, "Mode", "", 15);
            if (bottom.Text_CurrentHealth?.Text is { } hp) label.font = hp.font;
        }
        var bounds = anchor.rect;
        var top = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(bounds.center.x, bounds.yMax, 0)));
        panel.localPosition = new Vector3(top.x, top.y + 16, 0);
        badge.Paint(world, bottom, panel, state.Combat ? state.Weapon : 0);
        double left = clock.Remaining(now);
        bool cooling = left > 0;
        if (track!.gameObject.activeSelf != cooling) track.gameObject.SetActive(cooling);
        if (cooling)
        {
            fill!.anchorMax = new Vector2(Mathf.Clamp01((float)(left / ClassModeState.Cooldown)), 1);
            var fillColor = state.LabelNamesCombat(true) ? CombatCooldownFill : HarvestCooldownFill;
            if (fillImage!.color != fillColor) fillImage.color = fillColor;
        }
        string text = state.Label(cooling);
        if (cooling) text += "  " + (Math.Ceiling(left * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "s";
        var color = state.LabelNamesCombat(cooling) ? CombatText : Color.white;
        if (label!.color != color) label.color = color;
        if (label.text != text) label.text = text;
    }
}
