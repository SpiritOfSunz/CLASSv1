using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

// Reject individual player requests before their native inventory jobs run.
// Never suppress the whole system or alter a weapon prefab.
[HarmonyPatch]
internal static class WeaponLock
{
    [HarmonyPrefix, HarmonyPatch(typeof(EquipItemSystem), nameof(EquipItemSystem.OnUpdate))]
    private static void Equip(EquipItemSystem __instance) => Filter(__instance, __instance._EventQuery);
    [HarmonyPrefix, HarmonyPatch(typeof(EquipItemFromInventorySystem), nameof(EquipItemFromInventorySystem.OnUpdate))]
    private static void EquipFrom(EquipItemFromInventorySystem __instance) => Filter(__instance, __instance._Query);
    [HarmonyPrefix, HarmonyPatch(typeof(UnEquipItemSystem), nameof(UnEquipItemSystem.OnUpdate))]
    private static void Unequip(UnEquipItemSystem __instance) => Filter(__instance, __instance._Query);
    [HarmonyPrefix, HarmonyPatch(typeof(EquipmentTransferSystem), nameof(EquipmentTransferSystem.OnUpdate))]
    private static void Transfer(EquipmentTransferSystem __instance) => Filter(__instance, __instance._Query);
    [HarmonyPrefix, HarmonyPatch(typeof(MoveItemBetweenInventoriesSystem), nameof(MoveItemBetweenInventoriesSystem.OnUpdate))]
    private static void Move(MoveItemBetweenInventoriesSystem __instance) => Filter(__instance, __instance._MoveItemBetweenInventoriesEventQuery);
    [HarmonyPrefix, HarmonyPatch(typeof(DropInventoryItemSystem), nameof(DropInventoryItemSystem.OnUpdate))]
    private static void DropFrom(DropInventoryItemSystem __instance) => Filter(__instance, __instance._Query);
    [HarmonyPrefix, HarmonyPatch(typeof(EquipServantItemFromInventorySystem), nameof(EquipServantItemFromInventorySystem.OnUpdate))]
    private static void Servant(EquipServantItemFromInventorySystem __instance) => Filter(__instance, __instance._Query);
    [HarmonyPrefix, HarmonyPatch(typeof(EquipServantItemSystem), nameof(EquipServantItemSystem.OnUpdate))]
    private static void ServantSlot(EquipServantItemSystem __instance) => Filter(__instance, __instance._EventQuery);
    [HarmonyPrefix, HarmonyPatch(typeof(DropItemSystem), nameof(DropItemSystem.OnUpdate))]
    private static void Drop(DropItemSystem __instance)
    {
        Filter(__instance, __instance._EventQuery);
        Filter(__instance, __instance._EventQuery2);
        Filter(__instance, __instance._EventQuery3);
    }

    private static void Filter(ComponentSystemBase system, EntityQuery query)
    {
        if (query.IsEmptyIgnoreFilter) return;
        var em = system.EntityManager;
        var requests = query.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var request in requests)
            {
                if (!em.HasComponent<FromCharacter>(request)) continue;
                var actor = em.GetComponentData<FromCharacter>(request).Character;
                if (!HarvestTrial.WeaponLocked(actor) || !ChangesWeapon(system, request, actor)) continue;
                em.DestroyEntity(request);
                ClassProbe.Events.LogInfo($"CombatWeaponLock actor={actor} rejected={system.GetType().Name}");
            }
        }
        finally { requests.Dispose(); }
    }

    private static bool ChangesWeapon(ComponentSystemBase system, Entity ev, Entity actor)
    {
        var em = system.EntityManager;
        Entity Inventory(NetworkId net) => system.World.GetExistingSystemManaged<ServerScriptMapper>()
            .GetSingleton<NetworkIdSystem.Singleton>()._NetworkIdLookupMap.TryGetValue(net, out var e) ? e : Entity.Null;
        bool Read(Entity inventory, int index, out InventoryBuffer row)
        {
            row = default;
            if (index < 0 || !em.Exists(inventory) || !em.HasBuffer<InventoryBuffer>(inventory)) return false;
            var slots = em.GetBuffer<InventoryBuffer>(inventory, true);
            if (index >= slots.Length) return false;
            row = slots[index];
            return row.ItemType.GuidHash != 0;
        }
        bool Weapon(Entity inventory, int i) => Read(inventory, i, out var row) &&
            WeaponClasses.TryEquipment(system.World, row.ItemType, out var data) && data.EquipmentType == EquipmentType.Weapon;
        bool Locked(Entity inventory, int i) => Read(inventory, i, out var row) && HarvestTrial.IsLockedItem(actor, row.ItemEntity._Entity);

        if (em.HasComponent<EquipItemEvent>(ev))
            return InventoryUtilities.TryGetInventoryEntity(em, actor, out var inv) && Weapon(inv, em.GetComponentData<EquipItemEvent>(ev).SlotIndex);
        if (em.HasComponent<EquipItemFromInventoryEvent>(ev))
        {
            var e = em.GetComponentData<EquipItemFromInventoryEvent>(ev);
            return Weapon(Inventory(e.FromInventory), e.SlotIndex);
        }
        if (em.HasComponent<UnequipItemEvent>(ev)) return em.GetComponentData<UnequipItemEvent>(ev).EquipmentType == EquipmentType.Weapon;
        if (em.HasComponent<EquipmentToEquipmentTransferEvent>(ev)) return em.GetComponentData<EquipmentToEquipmentTransferEvent>(ev).EquipmentType == EquipmentType.Weapon;
        if (em.HasComponent<DropEquippedItemEvent>(ev)) return em.GetComponentData<DropEquippedItemEvent>(ev).EquipmentType == EquipmentType.Weapon;
        if (em.HasComponent<DropItemAtSlotEvent>(ev))
            return InventoryUtilities.TryGetInventoryEntity(em, actor, out var dropBag) && Locked(dropBag, em.GetComponentData<DropItemAtSlotEvent>(ev).SlotIndex);
        if (em.HasComponent<EquipServantItemEvent>(ev))
            return InventoryUtilities.TryGetInventoryEntity(em, actor, out var servantBag) && Locked(servantBag, em.GetComponentData<EquipServantItemEvent>(ev).SlotIndex);
        if (em.HasComponent<DropInventoryItemEvent>(ev))
        {
            var e = em.GetComponentData<DropInventoryItemEvent>(ev);
            return Locked(Inventory(e.Inventory), e.SlotIndex);
        }
        if (em.HasComponent<EquipServantItemFromInventoryEvent>(ev))
        {
            var e = em.GetComponentData<EquipServantItemFromInventoryEvent>(ev);
            return Locked(Inventory(e.FromInventory), e.SlotIndex);
        }
        if (em.HasComponent<MoveItemBetweenInventoriesEvent>(ev))
        {
            var e = em.GetComponentData<MoveItemBetweenInventoriesEvent>(ev);
            return Locked(Inventory(e.FromInventory), e.FromSlot) || Locked(Inventory(e.ToInventory), e.ToSlot);
        }
        return em.HasComponent<DropEntireInventoryEvent>(ev);
    }
}
