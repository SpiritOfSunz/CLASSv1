using System;
using System.Globalization;
using HarmonyLib;
using Il2CppInterop.Runtime;
using ProjectM;
using ProjectM.Network;
using ProjectM.UI;
using Stunlock.Core;
using TMPro;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UI;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class CooldownHud
{
    private static readonly System.Collections.Generic.Dictionary<ClassSlot, Tile> Tiles = new()
    {
        [ClassSlot.Secondary] = new(ClassSlot.Secondary, ButtonInputAction.Primary, "Primary"),
        [ClassSlot.WeaponSkill3] = new(ClassSlot.WeaponSkill3, ButtonInputAction.WeaponSkill1, "WeaponSkill1"),
        [ClassSlot.WeaponSkill4] = new(ClassSlot.WeaponSkill4, ButtonInputAction.WeaponSkill2, "WeaponSkill2"),
        [ClassSlot.WeaponSkill5] = new(ClassSlot.WeaponSkill5, ButtonInputAction.TravelSkill, "Travel"),
        [ClassSlot.WeaponSkill6] = new(ClassSlot.WeaponSkill6, ButtonInputAction.OffensiveSpell, "Spell1")
    };
    private static bool Synchronized()
    {
        foreach (var slot in ClassSlots.Ordered) if (slot != ClassSlot.Secondary && !Tiles[slot].Countdown.Synchronized) return false;
        return true;
    }
    private static World? world;
    private static UICanvasBase? hud;
    private static BottomBarParent? bottom;
    private static WeaponClass? activeClass;
    private static RectTransform? debuffRow;
    private static HudRowLift debuffLift;
    private static readonly AbilityBarTooltips Tooltips = new();
    private static Entity ownerCharacter;
    private static ComponentType? tooltipType;
    private static double nextPaint, nextSync;

    [HarmonyPatch(typeof(UICanvasSystem), nameof(UICanvasSystem.UpdateHideIfDisabled))]
    [HarmonyPostfix]
    private static void BindCanvas(UICanvasSystem __instance, UICanvasBase canvas)
    {
        if (canvas == null || canvas.BottomBarParent == null) return;
        if (world != null && world.Pointer != __instance.World.Pointer) Clear();
        world = __instance.World;
        hud = canvas;
    }

    internal static void Tick(double now)
    {
        if (now < nextPaint) return;
        nextPaint = now + 0.05;
        if (world == null || !world.IsCreated || hud == null || hud.BottomBarParent == null ||
            !ProbeInput.IsTestWorld(world) ||
            !ConsoleShared.TryGetLocalCharacterInCurrentWorld(out var character, world))
        {
            if (ownerCharacter != Entity.Null) ClearTile();
            ClassModeHud.Clear();
            return;
        }

        var em = world.EntityManager;
        if (!em.Exists(character)) { ClassModeHud.Clear(); ClearTile(); return; }
        ClassModeHud.Tick(world, character, hud.BottomBarParent, now);
        if (!ClassModeHud.InCombat(world) || !em.HasComponent<Equipment>(character) ||
            ClassModeHud.Selected(world, em.GetComponentData<Equipment>(character)) is not { } definition)
        {
            if (ownerCharacter != Entity.Null) ClearTile();
            return;
        }
        if (bottom == null || !bottom.transform.IsChildOf(hud.BottomBarParent) || ownerCharacter != character || activeClass != definition)
        {
            ClearTile();
            bottom = hud.BottomBarParent.GetComponentInChildren<BottomBarParent>();
            if (bottom == null || bottom.AbilityBar == null) return;
            ownerCharacter = character;
            activeClass = definition;
        }
        var bar = bottom.AbilityBar;
        if (bar == null || !bar.isActiveAndEnabled)
        {
            ClearTile();
            return;
        }
        if (now >= nextSync)
        {
            nextSync = Synchronized() ? double.PositiveInfinity : now + 3;
            ChatHelper.SendChatMessageOfType(em, ".classhud true true", ChatMessageType.Local, default);
        }
        var row = bottom.BuffBarParent?.DebuffParent?.GetComponent<RectTransform>();
        var unlocks = ClassModeHud.Unlocks(world, em.GetComponentData<Equipment>(character));
        var parent = bar.GetComponent<RectTransform>();
        float lift = 0;
        foreach (var slot in ClassSlots.Ordered)
        {
            var tile = Tiles[slot];
            if (!unlocks.Allows(slot)) { tile.SetVisible(false); continue; }
            if (!tile.Align(bar, parent)) continue;
            tile.SetVisible(true);
            if (row != null) lift = Mathf.Max(lift, tile.HeightAboveNative(row.parent));
            tile.Paint(world, bottom, character, definition, now);
        }
        PositionDebuffs(row, lift);
    }

    private static void PositionDebuffs(RectTransform? row, float lift)
    {
        if (debuffRow != row)
        {
            if (debuffRow != null) SetHeight(debuffRow, 0);
            debuffLift = default;
            debuffRow = row;
        }
        if (row != null) SetHeight(row, lift);

        static void SetHeight(RectTransform rect, float height)
        {
            var position = rect.anchoredPosition;
            float y = debuffLift.Position(position.y, height);
            if (!Mathf.Approximately(y, position.y)) rect.anchoredPosition = new(position.x, y);
        }
    }

    [HarmonyPatch(typeof(ClientChatSystem), nameof(ClientChatSystem.OnUpdate))]
    [HarmonyPrefix]
    private static void ReadSnapshots(ClientChatSystem __instance)
    {
        var query = __instance._ReceiveChatMessagesQuery;
        if (query.IsEmptyIgnoreFilter) return;
        var em = __instance.EntityManager;
        var messages = query.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var entity in messages)
            {
                if (!em.HasComponent<ChatMessageServerEvent>(entity)) continue;
                var message = em.GetComponentData<ChatMessageServerEvent>(entity);
                if (message.MessageType != ServerChatMessageType.System) continue;
                var text = message.MessageText.Value;
                if (text == ClassModeState.HostAnnouncement)
                {
                    ProbeInput.RecognizeHost(__instance.World);
                    em.DestroyEntity(entity);
                    continue;
                }
                if (!ProbeInput.IsTestWorld(__instance.World)) continue;
                if (ClassNameplates.Receive(__instance.World, text)) { em.DestroyEntity(entity); continue; }
                if (CombatHotbar.ReadSnapshot(__instance.World, text)) { em.DestroyEntity(entity); continue; }
                if (ClassModeState.TryRead(text, out var mode, out var sent))
                {
                    ClassModeHud.Accept(__instance.World, mode, sent);
                    em.DestroyEntity(entity);
                    continue;
                }
                if (!CooldownSnapshot.TryRead(text, out var received, out var skill))
                {
                    if (text.Contains("Elusive Strike is blocked during your current action or state.") ||
                        text.Contains("Equip the Iron Reaper for the separate-key test.") ||
                        text.Contains("Q must show Tendon Swing."))
                        ProbeInput.Events.LogInfo($"Server declined Elusive Strike utc={DateTime.UtcNow:O}: {text}");
                    continue;
                }
                if (ownerCharacter != Entity.Null && world?.Pointer == __instance.World.Pointer &&
                    activeClass?.Kit.CooldownSlot(skill) is { } slot)
                {
                    double now = Time.realtimeSinceStartupAsDouble;
                    var countdown = Tiles[slot].Countdown;
#if CLASSV1_DEV
                    bool first = !countdown.Synchronized;
#endif
                    if (countdown.Accept(received, now))
                    {
#if CLASSV1_DEV
                        if (first) ProbeInput.Events.LogInfo($"{skill} HUD synchronized with the server.");
#endif
                        if (Synchronized()) nextSync = double.PositiveInfinity;
                    }
                }
                em.DestroyEntity(entity);
            }
        }
        finally { messages.Dispose(); }
    }

    [HarmonyPatch(typeof(UICanvasSystem), nameof(UICanvasSystem.OnDestroy))]
    [HarmonyPrefix]
    private static void OnCanvasDestroyed(UICanvasSystem __instance)
    {
        if (world?.Pointer == __instance.World.Pointer) Clear();
    }

    internal static void Clear()
    {
        ClassModeHud.Clear();
        ClearTile();
        world = null;
        hud = null;
    }

    private static void ClearTile()
    {
        PositionDebuffs(null, 0);
        Tooltips.Clear();
        foreach (var tile in Tiles.Values) tile.Reset();
        bottom = null;
        activeClass = null;
        ownerCharacter = Entity.Null;
        nextSync = 0;
    }

    internal static void RefreshKeyLabel()
    {
        foreach (var tile in Tiles.Values) tile.RefreshKey();
    }

    private sealed class Tile
    {
        private readonly ClassSlot slot;
        private readonly string entryName;
        private readonly ButtonInputAction column;
        private RectTransform? anchor, box;
        internal HudCountdown Countdown { get; private set; } = new();
        private GameObject? panel;
        private Image? icon, shade;
        private TextMeshProUGUI? timer, fallbackName, keyLabel;
        private double nextIconLookup;
        private int iconGroup;
        private int displayedTenths = int.MinValue;
        private float displayedFill = -1;

        internal Tile(ClassSlot slot, ButtonInputAction column, string suffix)
        {
            this.slot = slot;
            this.column = column;
            entryName = "AbilityBarEntry_" + suffix;
        }

        internal bool Align(AbilityBarParent bar, RectTransform parent)
        {
            if (anchor == null)
            {
                var entries = bar.Entries;
                if (entries == null) return false;
                AbilityBarEntry? candidate = null;
                var actions = AbilityBarParent.INPUTS;
                for (int i = 0; i < entries.Count; i++)
                {
                    var entry = entries[i];
                    if (entry == null) continue;
                    if (entry.name == entryName) { candidate = entry; break; }
                    if (actions != null && i < actions.Length && actions[i] == column) candidate = entry;
                }
                anchor = candidate?.AbilityIconImage?.rectTransform;
                if (anchor == null) return false;
                ProbeInput.Events.LogInfo($"Aligned {slot.Label()} above {candidate!.name}.");
            }
            var bounds = anchor.rect;
            var lo = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(bounds.xMin, bounds.yMin)));
            var hi = parent.InverseTransformPoint(anchor.TransformPoint(new Vector3(bounds.xMax, bounds.yMax)));
            var size = new Vector2(hi.x - lo.x, hi.y - lo.y);
            if (size.x <= 0 || size.y <= 0) return false;
            if (box == null) Create(parent);
            var position = new Vector3((lo.x + hi.x) * .5f, hi.y + 22 + size.y * .5f, 0);
            if (box!.sizeDelta != size) box.sizeDelta = size;
            if (box.localPosition != position) box.localPosition = position;
            return true;
        }

        internal void SetVisible(bool visible)
        {
            if (panel != null && panel.activeSelf != visible) panel.SetActive(visible);
        }

        internal void Reset()
        {
            if (panel != null) UnityEngine.Object.Destroy(panel);
            panel = null;
            box = anchor = null;
            iconGroup = 0;
            icon = shade = null;
            timer = fallbackName = keyLabel = null;
            Countdown = new HudCountdown();
            displayedTenths = int.MinValue;
            displayedFill = -1;
            nextIconLookup = 0;
        }

        internal float HeightAboveNative(Transform reference)
        {
            var top = reference.InverseTransformPoint(box!.TransformPoint(new Vector3(box.rect.center.x, box.rect.yMax)));
            var nativeTop = reference.InverseTransformPoint(anchor!.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMax)));
            return top.y - nativeTop.y;
        }

        private void Create(RectTransform parent)
        {
            var center = new Vector2(.5f, .5f);
            box = Child("CLASSv1 " + slot.Label(), parent, center, center, Vector2.zero, Vector2.zero);
            panel = box.gameObject;
            panel.AddComponent<LayoutElement>().ignoreLayout = true;
            Picture(box, new Color32(135, 143, 153, 255)).raycastTarget = true;
            Tooltips.Listen(box);
            var face = Child("Ability", box, Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2));
            Picture(face, new Color32(24, 27, 34, 255));
            var art = Child("Icon", face, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            icon = Picture(art, Color.white);
            icon.enabled = false;
            fallbackName = Label(face, "Ability name", slot.Label().Replace("Weapon ", ""), 12);
            var veil = Child("Cooldown cover", face, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            shade = Picture(veil, new Color32(6, 9, 13, 173));
            timer = Label(face, "Time remaining", slot == ClassSlot.Secondary ? "" : "…", 21);
            if (slot == ClassSlot.Secondary) shade.enabled = false;
            var key = Child("Key binding", box, Vector2.zero, Vector2.right, new Vector2(0, -14), new Vector2(0, 1));
            Picture(key, new Color32(22, 23, 29, 240));
            keyLabel = Label(key, "Key", "", 13);
            keyLabel.enableAutoSizing = true;
            keyLabel.fontSizeMin = 7;
            keyLabel.fontSizeMax = 13;
            RefreshKey();
        }

        internal void RefreshKey()
        {
            if (keyLabel != null) keyLabel.text = StrikeBindingMenu.Display(
                ProbeInput.Key(slot));
        }

        internal void Paint(World world, BottomBarParent bar, Entity actor, WeaponClass definition, double now)
        {
            var skill = definition.Kit[slot];
            int group = slot == ClassSlot.Secondary ? NativeSlasherInput.HudGroup(world, actor, skill) :
                Countdown.CanRecast ? skill.RecastGroup() : (int)skill;
            Tooltips.Paint(world, bar, box!, group, definition, slot);
            if (iconGroup != group)
            {
                iconGroup = group;
                icon!.sprite = null;
                icon.enabled = false;
                fallbackName!.gameObject.SetActive(!Countdown.CanRecast);
                nextIconLookup = 0;
            }
            if (icon!.sprite == null && now >= nextIconLookup)
            {
                nextIconLookup = now + 3;
                var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
                var em = world.EntityManager;
                if (prefabs != null && prefabs.GameDataInitialized &&
                    prefabs._PrefabGuidToEntityMap.TryGetValue(new PrefabGUID(group), out var prefab) && em.Exists(prefab))
                {
                    tooltipType ??= ComponentType.ReadOnly(Il2CppType.Of<AbilityTooltipData>());
                    if (em.HasComponent(prefab, tooltipType.Value))
                    {
                        var sprite = em.GetComponentObject<AbilityTooltipData>(prefab, tooltipType.Value)?.Icon;
                        if (sprite != null)
                        {
                            icon.sprite = sprite;
                            icon.enabled = true;
                            fallbackName!.gameObject.SetActive(false);
                        }
                    }
                }
            }
            if (!Countdown.Synchronized) return;
            double left = Countdown.Remaining(now);
            int tenths = Countdown.CanRecast ? -1 : (int)Math.Ceiling(left * 10);
            if (displayedTenths != tenths)
            {
                displayedTenths = tenths;
                timer!.fontSize = Countdown.CanRecast ? 14 : 21;
                timer.text = Countdown.CanRecast ? skill.RecastLabel() : tenths == 0 ? "" :
                    (tenths / 10d).ToString("0.0", CultureInfo.InvariantCulture);
            }
            float fill = left <= 0 || Countdown.CanRecast ? 0 : Mathf.Clamp01((float)(left / Countdown.Duration));
            if (fill != displayedFill)
            {
                displayedFill = fill;
                shade!.rectTransform.anchorMax = new Vector2(1, fill);
            }
        }
    }

    internal static Image Picture(RectTransform rect, Color color)
    {
        var picture = rect.gameObject.AddComponent<Image>();
        picture.color = color;
        picture.raycastTarget = false;
        return picture;
    }

    internal static RectTransform Child(string name, RectTransform parent, Vector2 min, Vector2 max, Vector2 lo, Vector2 hi)
    {
        var obj = new GameObject(name);
        obj.layer = parent.gameObject.layer;
        var rect = obj.AddComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = lo;
        rect.offsetMax = hi;
        return rect;
    }

    internal static TextMeshProUGUI Label(RectTransform parent, string name, string value, int size)
    {
        var rect = Child(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = size;
        text.enableWordWrapping = false;
        text.raycastTarget = false;
        return text;
    }
}
