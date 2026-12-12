using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using ProjectM.UI;
using Stunlock.Core;
using Unity.Entities;
using UnityEngine;

namespace ClassV1.Input;

[HarmonyPatch]
internal static class CombatHotbar
{
    internal const int Count = 8;
    private static readonly CombatItemRow hud = new();
    private static readonly InventoryBuffer[] snapshot = new InventoryBuffer[Count];
    private static readonly Dictionary<int, HudCountdown> itemCooldowns = new();
#if CLASSV1_DEV
    private static double observeBuffsUntil;
    private static string? visibleBuffs;
#endif
    private static World? world;
    private static Entity owner;
    private static bool combat;
    private static double nextSnapshotRequest;
    internal static int Revision { get; private set; }
    internal static bool InCombat => combat;
    internal static World? CurrentWorld => world;
    internal static Entity Owner => owner;

    internal static void Sync(World active, Entity actor, bool inCombat, ActionBarParent? bar)
    {
        if (world?.Pointer != active.Pointer || owner != actor)
        {
            Clear();
            world = active;
            owner = actor;
        }
        if (Time.realtimeSinceStartupAsDouble >= nextSnapshotRequest)
        {
            nextSnapshotRequest = Time.realtimeSinceStartupAsDouble + 2;
            Send(".classitem status 0 0 0");
        }
        combat = inCombat;
#if CLASSV1_DEV
        ObserveBuffBar(active);
#endif
        hud.Paint(bar, combat, active);
    }

    internal static bool ReadSnapshot(World active, string text)
    {
        if (text.StartsWith("[CLSITEMCAST] ", StringComparison.Ordinal))
        {
#if CLASSV1_DEV
            if (active.Pointer == world?.Pointer)
            {
                observeBuffsUntil = Time.realtimeSinceStartupAsDouble + 5;
                visibleBuffs = null;
            }
#endif
            return true;
        }
        if (text.StartsWith("[CLSITEMCD] ", StringComparison.Ordinal))
        {
            var parts = text.Split(' ');
            if (active.Pointer == world?.Pointer && parts.Length == 4 && int.TryParse(parts[1], out int id) &&
                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var sent) &&
                double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var end) &&
                double.IsFinite(sent) && double.IsFinite(end) && end > sent)
            {
                if (!itemCooldowns.TryGetValue(id, out var timer)) itemCooldowns[id] = timer = new();
                timer.Accept(new(sent, end, end - sent), Time.realtimeSinceStartupAsDouble);
            }
            return true;
        }
        const string prefix = "[CLSITEM] ";
        if (!text.StartsWith(prefix, StringComparison.Ordinal)) return false;
        if (world?.Pointer != active.Pointer) return true;
        var cells = text.Substring(prefix.Length).Split(' ');
        if (cells.Length != Count) return true;
        var next = new InventoryBuffer[Count];
        for (int i = 0; i < Count; i++)
        {
            var pair = cells[i].Split(',');
            if (pair.Length != 2 || !int.TryParse(pair[0], out int id) || !int.TryParse(pair[1], out int amount) ||
                amount < 0 || (amount == 0) != (id == 0)) return true;
            next[i] = new InventoryBuffer { ItemType = new PrefabGUID(id), Amount = amount };
        }
        nextSnapshotRequest = double.PositiveInfinity;
        for (int i = 0; i < Count; i++)
        {
            if (next[i].ItemType == snapshot[i].ItemType && next[i].Amount == snapshot[i].Amount) continue;
            Array.Copy(next, snapshot, Count);
            Revision++;
            break;
        }
        return true;
    }

    internal static double Cooldown(int item) => itemCooldowns.TryGetValue(item, out var timer)
        ? timer.Remaining(Time.realtimeSinceStartupAsDouble) : 0;

#if CLASSV1_DEV
    private static void ObserveBuffBar(World active)
    {
        if (Time.realtimeSinceStartupAsDouble >= observeBuffsUntil) return;
        var entries = active.GetExistingSystemManaged<BuffBarParentSystem>()?._Buffs;
        if (entries == null) return;
        var ids = new int[entries.Count];
        for (int i = 0; i < ids.Length; i++) ids[i] = entries[i].PrefabGUID.GuidHash;
        Array.Sort(ids);
        string current = string.Join(",", ids);
        if (current == visibleBuffs) return;
        visibleBuffs = current;
        ProbeInput.Events.LogInfo($"Stock buff bar after consumable: [{current}] utc={DateTime.UtcNow:O}");
    }
#endif

    private static void Send(string command) =>
        ChatHelper.SendChatMessageOfType(world!.EntityManager, command, ChatMessageType.Local, default);

    internal static bool Bag(out DynamicBuffer<InventoryBuffer> bag)
    {
        bag = default;
        if (world == null || !world.IsCreated) return false;
        var em = world.EntityManager;
        if (!em.Exists(owner)) return false;
        var pack = owner;
        if (!em.HasBuffer<InventoryBuffer>(pack))
        {
            var mapper = world.GetExistingSystemManaged<ClientScriptMapper>();
            // Omitting the index selects TryGetInventoryEntity<TManager>, which crashes in client IL2CPP.
            if (mapper == null || !InventoryUtilities.TryGetInventoryEntity(
                    clientGameManager: mapper._ClientGameManager, entity: owner, inventoryEntity: out pack, inventoryInstanceIndex: 0) ||
                !em.Exists(pack) || !em.HasBuffer<InventoryBuffer>(pack)) return false;
        }
        bag = em.GetBuffer<InventoryBuffer>(pack, true);
        return true;
    }

    internal static bool Allowed(PrefabGUID id, out ItemData item)
    {
        item = default;
        if (world == null || id.GuidHash == 0) return false;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (prefabs == null || !prefabs._PrefabLookupMap.TryGetValue(id, out var prefab) ||
            !world.EntityManager.HasComponent<ItemData>(prefab)) return false;
        var em = world.EntityManager;
        item = em.GetComponentData<ItemData>(prefab);
        return (item.ItemCategory & ItemCategory.Weapon) == 0 &&
            (!em.HasComponent<EquippableData>(prefab) || em.GetComponentData<EquippableData>(prefab).EquipmentType != EquipmentType.Weapon);
    }

    internal static bool Assign(int slot, int source, PrefabGUID expected = default, Entity? expectedEntity = null)
    {
        if (world == null || (uint)slot >= Count) return false;
        if (source == -1) return Withdraw(slot, -1);
        if (!Bag(out var bag) || (uint)source >= (uint)bag.Length) return false;
        var row = bag[source];
        if (row.Amount <= 0 || row.ItemType != expected ||
            (expectedEntity.HasValue && row.ItemEntity._Entity != expectedEntity.Value) || !Allowed(expected, out _)) return false;
        Send($".classitem put {slot} {source} {expected.GuidHash}");
        return true;
    }

    internal static bool Withdraw(int slot, int destination)
    {
        var row = Read(slot);
        if (world == null || row.Amount <= 0) return false;
        Send($".classitem take {slot} {destination} {row.ItemType.GuidHash}");
        return true;
    }

    internal static InventoryBuffer Read(int slot)
    {
        if ((uint)slot >= Count || world == null) return default;
        // The Combat container is a registered player bag reserved for explicit deposits.
        return snapshot[slot];
    }

    internal static ManagedItemData? Art(World w, int id) => id == 0 ? null :
        w.GetExistingSystemManaged<GameDataSystem>()?.ManagedDataRegistry.GetOrDefaultWithoutLogging<ManagedItemData>(new PrefabGUID(id));

    [HarmonyPrefix, HarmonyPatch(typeof(ActionBarParentMapper), nameof(ActionBarParentMapper.TryUseSlot))]
    private static bool Use(ActionBarParentMapper __instance, int slotIndex)
    {
        if (!combat || world?.Pointer != __instance.World.Pointer) return true;
        Activate(slotIndex, "native slot", __instance.World);
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ActionBarParentMapper), nameof(ActionBarParentMapper.OnEntryRightClicked))]
    private static bool Click(ActionBarParentMapper __instance, int index) => Use(__instance, index);

    internal static void ClickCombatSlot(int slot)
    {
        if (combat && world != null) Activate(slot, "right-click", world);
    }

    private static readonly int[] activationFrames = new int[Count];
    internal static void Activate(int slot, string input, World active)
    {
        if ((uint)slot >= Count || !combat || world?.Pointer != active.Pointer || activationFrames[slot] == Time.frameCount) return;
        activationFrames[slot] = Time.frameCount;
        var row = Read(slot);
        ProbeInput.Events.LogInfo($"Combat item input={input} slot={slot + 1} id={row.ItemType.GuidHash} count={row.Amount}.");
        if (row.Amount <= 0 || !Allowed(row.ItemType, out var item)) return;
        if (item.ItemType == ItemType.ItemBuilding) active.GetExistingSystemManaged<ActionBarParentMapper>().TryStartBuildingFromInventoryItem(row.ItemType);
        else Send($".classitem use {slot} -1 {row.ItemType.GuidHash}");
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ActionBarEntry), nameof(ActionBarEntry.OnBeginDrag))]
    private static bool AllowStockDrag() => !combat;
    [HarmonyPrefix, HarmonyPatch(typeof(ActionBarEntry), nameof(ActionBarEntry.OnDrop))]
    private static bool AllowStockDrop() => !combat;

    internal static void Clear()
    {
        world = null;
        hud.Clear();
        owner = Entity.Null;
        combat = false;
        nextSnapshotRequest = 0;
        Array.Clear(snapshot, 0, snapshot.Length);
        Revision++;
        itemCooldowns.Clear();
#if CLASSV1_DEV
        observeBuffsUntil = 0;
        visibleBuffs = null;
#endif
    }
}
