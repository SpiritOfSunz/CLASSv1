using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

public static partial class CombatInventory
{
    // The stock Drop All job moves inventory zero to a single loot bag. Make
    // the Combat stacks available to that job only while it owns the inventory.
    private sealed class BulkDrop
    {
        internal readonly Entity Actor, Pack, Storage;
        internal int Tail = -1;
        private readonly List<int> sourceSlots = new(Count);
        internal readonly List<(int Index, InventoryBuffer Item)> Protected = new();
        internal EquipmentSlot Weapon;

        internal BulkDrop(Entity actor, Entity pack, Entity storage)
        {
            Actor = actor;
            Pack = pack;
            Storage = storage;
        }

        internal void Prepare(EntityManager em, bool keepBars, bool keepEquippedBarCells)
        {
            var pack = em.GetBuffer<InventoryBuffer>(Pack);
            if (HarvestTrial.WeaponLocked(Actor) && em.HasComponent<Equipment>(Actor))
            {
                var equipment = em.GetComponentData<Equipment>(Actor);
                if (HarvestTrial.IsLockedItem(Actor, equipment.WeaponSlot.SlotEntity._Entity))
                {
                    Weapon = equipment.WeaponSlot;
                    equipment.WeaponSlot = default;
                    em.SetComponentData(Actor, equipment);
                }
                for (int i = 0; i < pack.Length; i++)
                    if (HarvestTrial.IsLockedItem(Actor, pack[i].ItemEntity._Entity)) Protect(pack, i);
            }
            if (keepBars)
            {
                foreach (var use in pending)
                    if (use.Actor == Actor && use.HasUnit(pack)) Protect(pack, use.PackSlot);
                return;
            }

            if (Storage == Entity.Null) return;
            var combat = em.GetBuffer<InventoryBuffer>(Storage);
            var gear = keepEquippedBarCells && em.HasComponent<Equipment>(Actor) ? em.GetComponentData<Equipment>(Actor) : default;
            Tail = pack.Length;
            for (int i = 0; i < Count; i++)
            {
                var row = combat[i];
                if (row.Amount <= 0 || (keepEquippedBarCells && row.ItemEntity._Entity != Entity.Null && gear.IsEquipped(row.ItemEntity._Entity))) continue;
                pack.Add(row);
                sourceSlots.Add(i);
                combat[i] = new InventoryBuffer { MaxAmountOverride = row.MaxAmountOverride };
                SetContainer(em, row, Pack);
            }
        }

        private void Protect(DynamicBuffer<InventoryBuffer> pack, int index)
        {
            var item = pack[index];
            Protected.Add((index, item));
            pack[index] = new InventoryBuffer { MaxAmountOverride = item.MaxAmountOverride };
        }

        internal void Finish(EntityManager em)
        {
            var pack = em.GetBuffer<InventoryBuffer>(Pack);
            if (Tail >= 0)
            {
                var combat = em.GetBuffer<InventoryBuffer>(Storage);
                for (int i = 0; i < sourceSlots.Count; i++)
                {
                    int slot = sourceSlots[i];
                    var row = pack[Tail + i];
                    row.MaxAmountOverride = combat[slot].MaxAmountOverride;
                    combat[slot] = row;
                    SetContainer(em, row, Storage);
                }
                pack.ResizeUninitialized(Tail);
            }
            foreach (var cell in Protected) pack[cell.Index] = cell.Item;
            if (Weapon.SlotEntity._Entity != Entity.Null)
            {
                var equipment = em.GetComponentData<Equipment>(Actor);
                equipment.WeaponSlot = Weapon;
                em.SetComponentData(Actor, equipment);
            }
            pending.RemoveAll(use => use.Actor == Actor && !use.HasUnit(pack));
        }

        private static void SetContainer(EntityManager em, InventoryBuffer row, Entity container)
        {
            var instance = row.ItemEntity._Entity;
            if (row.Amount > 0 && em.HasComponent<InventoryItem>(instance))
            {
                var item = em.GetComponentData<InventoryItem>(instance);
                item.ContainerEntity = container;
                em.SetComponentData(instance, item);
            }
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(DropItemSystem), nameof(DropItemSystem.DropEntireInventoryJob_Execute))]
    private static void OpenBulkDrop(DropItemSystem __instance, out List<BulkDrop>? __state)
    {
        __state = null;
        var query = __instance._EventQuery3;
        if (query.IsEmptyIgnoreFilter) return;
        var em = __instance.EntityManager;
        var events = query.ToEntityArray(Allocator.Temp);
        try
        {
            var settings = new Dictionary<Entity, (bool KeepBars, bool KeepEquippedBarCells)>();
            foreach (var evt in events)
            {
                var actor = em.GetComponentData<FromCharacter>(evt).Character;
                var setting = em.GetComponentData<DropEntireInventoryEvent>(evt).Setting;
                bool keep = setting is DropEntireInventorySetting.ExceptAnythingInActionBar or
                    DropEntireInventorySetting.ExceptAnythingInActionBarOrEquipped;
                bool keepEquipped = keep || setting is DropEntireInventorySetting.ExceptEquippedInActionBar or
                    DropEntireInventorySetting.ExceptAnyEquipped or DropEntireInventorySetting.ExceptAnyWeaponInActionBarOrAnyEquipped;
                if (settings.TryGetValue(actor, out var prior))
                {
                    keep &= prior.KeepBars;
                    keepEquipped &= prior.KeepEquippedBarCells;
                }
                settings[actor] = (keep, keepEquipped);
            }
            foreach (var request in settings)
            {
                var actor = request.Key;
                if ((!Find(__instance.World, actor, out var storage) && !HarvestTrial.WeaponLocked(actor)) ||
                    !InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack)) continue;
                var drop = new BulkDrop(actor, pack, storage);
                (__state ??= new()).Add(drop);
                drop.Prepare(em, request.Value.KeepBars, request.Value.KeepEquippedBarCells);
            }
        }
        finally { events.Dispose(); }
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(DropItemSystem), nameof(DropItemSystem.DropEntireInventoryJob_Execute))]
    private static void CloseBulkDrop(DropItemSystem __instance, List<BulkDrop>? __state)
    {
        if (__state == null) return;
        foreach (var drop in __state) drop.Finish(__instance.EntityManager);
        foreach (var drop in __state) Notify(__instance.World, drop.Actor);
    }
}
