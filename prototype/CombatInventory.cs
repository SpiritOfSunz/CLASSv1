using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Network;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using VampireCommandFramework;

namespace ClassV1.Probe;

[HarmonyPatch]
public static partial class CombatInventory
{
    internal const int Count = 8;
    private const long Filter = ~(long)ItemCategory.Weapon;
    private static readonly PrefabGUID ExternalInventory = new(1183666186);

    // Native possession checks enumerate inventory instances, including this bag.
    // Automatic item grants should continue to use the stock pickup destinations.
    private static readonly Dictionary<Entity, Entity> stores = new();
    private static bool indexed, itemPrefabsReady;

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.ServerLoadingCompleted))]
    private static void AttachSavedBags(ServerBootstrapSystem __instance)
    {
        EnterWorld(__instance.World);
        Index(__instance.World);
    }

    private static bool Owned(EntityManager em, Entity storage, Entity actor) =>
        em.Exists(storage) && em.HasComponent<InventoryConnection>(storage) &&
        em.GetComponentData<InventoryConnection>(storage).InventoryOwner == actor &&
        em.HasBuffer<InventoryBuffer>(storage) && em.GetBuffer<InventoryBuffer>(storage, true).Length == Count;

    private static void Index(World world)
    {
        var em = world.EntityManager;
        var query = em.CreateEntityQuery(new EntityQueryDesc {
            All = new[] { ComponentType.ReadOnly<InventoryConnection>(), ComponentType.ReadOnly<RestrictedInventory>(),
                ComponentType.ReadOnly<InventoryBuffer>() }, Options = EntityQueryOptions.IncludeDisabledEntities
        });
        var entities = query.ToEntityArray(Allocator.Temp);
        query.Dispose();
        try
        {
            foreach (var storage in entities)
            {
                var rule = em.GetComponentData<RestrictedInventory>(storage);
                if (rule.RestrictedItemType != ExternalInventory && (long)rule.RestrictedItemCategory != Filter) continue;
                var actor = em.GetComponentData<InventoryConnection>(storage).InventoryOwner;
                if (!em.Exists(actor) || !em.HasComponent<PlayerCharacter>(actor) || !Owned(em, storage, actor)) continue;
                if (!em.HasBuffer<InventoryInstanceElement>(actor)) continue;
                if (rule.RestrictedItemType != ExternalInventory)
                {
                    var rows = em.GetBuffer<InventoryInstanceElement>(actor, true);
                    bool legacy = false;
                    for (int j = 1; j < rows.Length; j++)
                        if (rows[j].ExternalInventoryEntity._Entity == storage && rows[j].RestrictedCategory == Filter)
                        { legacy = true; break; }
                    if (!legacy) continue;
                }
                RegisterBag(em, actor, storage);
                stores[actor] = storage;
            }
        }
        finally { entities.Dispose(); }
        indexed = true;
    }

    private static void RegisterBag(EntityManager em, Entity actor, Entity storage)
    {
        var links = em.GetBuffer<InventoryInstanceElement>(actor);
        var bag = new InventoryInstanceElement {
            Category = InventoryInstanceElement.InstanceCategory.Bag, Slots = Count, MaxSlots = Count,
            ExternalInventoryEntity = storage, ExternalInventoryEntityPrefabGuid = ExternalInventory,
            RestrictedType = ExternalInventory
        };
        for (int i = 1; i < links.Length; i++)
        {
            if (links[i].ExternalInventoryEntity._Entity != storage) continue;
            links[i] = bag;
            Restrict(em, storage, ExternalInventory);
            return;
        }
        links.Add(bag);
        Restrict(em, storage, ExternalInventory);
    }

    // Resource hits use a separate native payout path that bypasses the add-item
    // hook below. Omit only the attacker's Combat link while that update runs.
    // The real storage, its stacks and every other bag stay intact.
    internal readonly record struct HarvestLink(Entity Actor, int Index, InventoryInstanceElement Link);

    internal static bool HasRegisteredBags(World world) => stores.Count != 0 && activeWorld == world.Pointer;

    internal static void ReserveForHarvest(EntityManager em, Entity actor, ref List<HarvestLink>? reserved)
    {
        if (!stores.TryGetValue(actor, out var storage) || !em.HasBuffer<InventoryInstanceElement>(actor)) return;
        var links = em.GetBuffer<InventoryInstanceElement>(actor);
        for (int i = 1; i < links.Length; i++)
        {
            var link = links[i];
            if (link.ExternalInventoryEntity._Entity != storage || link.RestrictedType != ExternalInventory) continue;
            (reserved ??= new()).Add(new HarvestLink(actor, i, link));
            links.RemoveAt(i);
            return;
        }
    }

    internal static void RestoreAfterHarvest(EntityManager em, List<HarvestLink> reserved)
    {
        foreach (var entry in reserved)
        {
            var storage = entry.Link.ExternalInventoryEntity._Entity;
            if (!em.HasBuffer<InventoryInstanceElement>(entry.Actor) || !Owned(em, storage, entry.Actor)) continue;
            var links = em.GetBuffer<InventoryInstanceElement>(entry.Actor);
            bool linked = false;
            for (int i = 0; i < links.Length; i++)
                if (links[i].ExternalInventoryEntity._Entity == storage) { linked = true; break; }
            if (!linked) links.Insert(Math.Min(entry.Index, links.Length), entry.Link);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(InventoryUtilitiesServer), nameof(InventoryUtilitiesServer.Internal_TryAddItemInInventory))]
    private static bool SkipAutomaticDeposit(AddItemSettings addItemSettings, Entity inventoryEntity, int itemAmount, ref AddItemResponse __result)
    {
        var em = addItemSettings.EntityManager;
        if (!em.HasComponent<RestrictedInventory>(inventoryEntity) ||
            em.GetComponentData<RestrictedInventory>(inventoryEntity).RestrictedItemType != ExternalInventory ||
            !em.HasComponent<InventoryConnection>(inventoryEntity)) return true;
        var actor = em.GetComponentData<InventoryConnection>(inventoryEntity).InventoryOwner;
        if (!em.HasComponent<PlayerCharacter>(actor) || !Owned(em, inventoryEntity, actor)) return true;
        __result = new AddItemResponse { Result = AddItemResult.Failed_InventoryFull, RemainingAmount = itemAmount, Slot = -1 };
        return false;
    }

    private static bool Find(World world, Entity actor, out Entity storage)
    {
        var em = world.EntityManager;
        storage = Entity.Null;
        if (!em.Exists(actor) || !em.HasBuffer<InventoryInstanceElement>(actor)) return false;
        if (!indexed) Index(world);
        if (stores.TryGetValue(actor, out storage) && Owned(em, storage, actor)) return true;
        // Also migrate a legacy link on a character loaded after the world index.
        var links = em.GetBuffer<InventoryInstanceElement>(actor, true);
        for (int i = 1; i < links.Length; i++)
        {
            var link = links[i];
            if (link.Slots != Count || link.MaxSlots != Count ||
                (link.RestrictedType != ExternalInventory && link.RestrictedCategory != Filter)) continue;
            storage = link.ExternalInventoryEntity._Entity;
            if (!Owned(em, storage, actor)) return false;
            RegisterBag(em, actor, storage);
            stores[actor] = storage;
            return true;
        }
        storage = Entity.Null;
        return false;
    }

    internal static bool Ensure(World world, Entity actor)
    {
        if (Find(world, actor, out var existing)) return true;
        var em = world.EntityManager;
        if (existing != Entity.Null || !em.Exists(actor) || !em.HasBuffer<InventoryInstanceElement>(actor)) return false;
        // Recheck persistent containers before allocating for a newly loaded actor.
        Index(world);
        if (stores.TryGetValue(actor, out existing) && Owned(em, existing, actor)) return true;
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (!prefabs._PrefabLookupMap.TryGetValue(ExternalInventory, out var template)) return false;
        InventoryUtilitiesServer.InstantiateExternalInventory(em, template, actor, Count, 0, ExternalInventory, Count);
        return Find(world, actor, out _);
    }

    private static void Restrict(EntityManager em, Entity storage, PrefabGUID type)
    {
        var rule = new RestrictedInventory { RestrictedItemType = type };
        if (em.HasComponent<RestrictedInventory>(storage)) em.SetComponentData(storage, rule);
        else em.AddComponentData(storage, rule);
    }

    internal static string? Move(World world, Entity actor, bool deposit, int combatSlot, int packSlot, int expected)
    {
        var em = world.EntityManager;
        if ((uint)combatSlot >= Count || expected == 0 || !Find(world, actor, out var storage) ||
            !InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack)) return "Combat inventory is unavailable.";
        var packRows = em.GetBuffer<InventoryBuffer>(pack, true);
        var combatRows = em.GetBuffer<InventoryBuffer>(storage, true);
        if (packSlot < (deposit ? 0 : -1) || packSlot >= packRows.Length) return "Invalid backpack slot.";
        var row = deposit ? packRows[packSlot] : combatRows[combatSlot];
        if (row.ItemType.GuidHash != expected || row.Amount <= 0) return "That stack has moved.";
        var prefabs = world.GetExistingSystemManaged<PrefabCollectionSystem>();
        if (!prefabs._PrefabLookupMap.TryGetValue(row.ItemType, out var prefab) || !em.HasComponent<ItemData>(prefab))
            return "Unknown item.";
        if (deposit && ((em.GetComponentData<ItemData>(prefab).ItemCategory & ItemCategory.Weapon) != 0 ||
            (em.HasComponent<EquippableData>(prefab) && em.GetComponentData<EquippableData>(prefab).EquipmentType == EquipmentType.Weapon)))
            return "Weapons belong on the Harvest row.";
        if (deposit && combatRows[combatSlot].Amount > 0 && combatRows[combatSlot].ItemType != row.ItemType)
            return "Return the other Combat stack to your backpack first.";
        if (!deposit && packSlot >= 0 && packRows[packSlot].Amount > 0 && packRows[packSlot].ItemType != row.ItemType)
            return "Choose an empty backpack slot or a matching stack.";
        // A right-click supplies -1 so the native mover chooses stacks and free
        // cells exactly as it does for a quick transfer into the normal inventory.
        var game = world.GetExistingSystemManaged<GameDataSystem>();
        // Admit this item into the reserved row only for the explicit deposit.
        MoveItemResponse result;
        try
        {
            if (deposit) Restrict(em, storage, row.ItemType);
            result = InventoryUtilitiesServer.TryMoveItem(em, game.ItemHashLookupMap, deposit ? pack : storage,
                deposit ? packSlot : combatSlot, deposit ? storage : actor, deposit ? combatSlot : packSlot,
                false, deposit ? default : new Il2CppSystem.Nullable_Unboxed<int>(0), row.Amount);
        }
        finally { if (deposit) Restrict(em, storage, ExternalInventory); }
        int remaining = em.GetBuffer<InventoryBuffer>(storage, true)[combatSlot].Amount;
        ClassProbe.Events.LogInfo($"Combat inventory {(deposit ? "deposit" : "withdraw")} slot={combatSlot + 1} packIndex={packSlot} item={expected} requested={row.Amount} combatAfter={remaining} result={result.Result}");
        return (int)result.Result <= 1 ? null : $"Inventory move declined ({result.Result}).";
    }

    [Command("classitem", description: "Move a stack between your backpack and one of your eight Combat slots.")]
    public static void Transfer(ChatCommandContext ctx, string direction, int combatSlot, int packSlot, int item)
    {
        var world = WorldUtility.FindServerWorld();
        var actor = ctx.Event.SenderCharacterEntity;
        if (direction == "status" && world.EntityManager.Exists(actor)) { Notify(world, actor); return; }
        if (direction is not ("use" or "put" or "take") || !world.EntityManager.Exists(actor)) return;
        if (direction == "use" && !HarvestTrial.WeaponLocked(actor)) { ctx.Reply("Combat Mode is required."); return; }
        if (direction != "use" && pending.Exists(x => x.Actor == actor && (x.CombatSlot == combatSlot || x.PackSlot == packSlot)))
        { ctx.Reply("This Combat item is finishing its use."); return; }
        var error = direction == "use" ? Use(world, actor, combatSlot, item) :
            Move(world, actor, direction == "put", combatSlot, packSlot, item);
        if (error != null)
        {
            if (direction == "use") ClassProbe.Events.LogInfo($"Combat item input declined slot={combatSlot + 1} item={item}: {error}");
            ctx.Reply(error);
        }
        Notify(world, actor);
    }

    private static readonly Dictionary<Entity, string> lastSnapshot = new();
    private static readonly HashSet<Entity> changedOwners = new();

    [HarmonyPrefix, HarmonyPatch(typeof(ReactToInventoryChangedSystem), nameof(ReactToInventoryChangedSystem.OnUpdate))]
    private static void OnInventoryEvents(ReactToInventoryChangedSystem __instance)
    {
        if (stores.Count == 0 || activeWorld != __instance.World.Pointer) return;
        var query = __instance.__query_2096870026_0;
        if (query.IsEmptyIgnoreFilter) return;
        var em = __instance.EntityManager;
        var events = query.ToComponentDataArray<InventoryChangedEvent>(Allocator.Temp);
        changedOwners.Clear();
        ResetCarriedBuffViews();
        try
        {
            foreach (var change in events)
            {
                var storage = change.InventoryEntity;
                if (!em.HasComponent<InventoryConnection>(storage)) continue;
                var owner = em.GetComponentData<InventoryConnection>(storage).InventoryOwner;
                if (stores.TryGetValue(owner, out var watched) && watched == storage) changedOwners.Add(owner);
            }
        }
        finally { events.Dispose(); }
        foreach (var owner in changedOwners) Sync(__instance.World, owner, false);
    }

    internal static void Notify(World world, Entity actor) => Sync(world, actor, true);

    private static void Sync(World world, Entity actor, bool force)
    {
        var em = world.EntityManager;
        if (!Find(world, actor, out var storage) || !em.HasComponent<PlayerCharacter>(actor)) return;
        var player = em.GetComponentData<PlayerCharacter>(actor).UserEntity;
        if (!em.HasComponent<User>(player) || !em.GetComponentData<User>(player).IsConnected) return;
        var rows = em.GetBuffer<InventoryBuffer>(storage, true);
        var cells = new string[Count];
        for (int i = 0; i < Count; i++) cells[i] = $"{rows[i].ItemType.GuidHash},{rows[i].Amount}";
        if (pending.Count > 0 && InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack))
        {
            var bag = em.GetBuffer<InventoryBuffer>(pack, true);
            foreach (var use in pending)
            {
                if (use.Actor != actor || !use.HasUnit(bag)) continue;
                var source = rows[use.CombatSlot];
                if (source.Amount == 0 || source.ItemType == use.Item.ItemType)
                    cells[use.CombatSlot] = $"{use.Item.ItemType.GuidHash},{source.Amount + 1}";
            }
        }
        var contents = string.Join(" ", cells);
        if (!force && lastSnapshot.TryGetValue(actor, out var last) && last == contents) return;
        lastSnapshot[actor] = contents;
        FixedString512Bytes snapshot = "[CLSITEM] " + contents;
        ServerChatUtils.SendSystemMessageToClient(em, em.GetComponentData<User>(player), ref snapshot);
    }

    private sealed record PendingUse(Entity Actor, int CombatSlot, int PackSlot, InventoryBuffer Item, int Before)
    {
        public Entity Request;
        public double ReturnAt;
        public bool HasUnit(DynamicBuffer<InventoryBuffer> bag)
        {
            if ((uint)PackSlot >= (uint)bag.Length) return false;
            var row = bag[PackSlot];
            return row.Amount == 1 && row.ItemType == Item.ItemType && row.ItemEntity._Entity == Item.ItemEntity._Entity;
        }
    }
    private static readonly List<PendingUse> pending = new();
    private static IntPtr activeWorld;

    // UseItemEvent can address only the primary inventory. For ordinary stacks there is
    // no per-item entity to move. Exchange exactly one unit between these two real
    // slots, retaining each slot's capacity override. Native use owns consumption.
    private static bool MovePlainUnit(DynamicBuffer<InventoryBuffer> source, int from,
        DynamicBuffer<InventoryBuffer> destination, int to, PrefabGUID expected, int limit)
    {
        var before = source[from];
        var target = destination[to];
        if (before.Amount <= 0 || before.ItemType != expected || before.ItemEntity._Entity != Entity.Null ||
            target.ItemEntity._Entity != Entity.Null || target.Amount < 0 || target.Amount >= limit ||
            (target.Amount > 0 && target.ItemType != expected)) return false;

        var remaining = before;
        if (--remaining.Amount == 0)
        {
            remaining = default;
            remaining.MaxAmountOverride = before.MaxAmountOverride;
        }
        var received = target;
        received.ItemType = expected;
        received.Amount++;
        source[from] = remaining;
        try { destination[to] = received; }
        catch { source[from] = before; throw; }
        return true;
    }

    private static string? Use(World world, Entity actor, int slot, int expected)
    {
        var em = world.EntityManager;
        if ((uint)slot >= Count || !Find(world, actor, out var storage) ||
            !InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack)) return "Combat inventory is unavailable.";
        var from = new FromCharacter { Character = actor, User = em.GetComponentData<PlayerCharacter>(actor).UserEntity };
        var prior = pending.Find(x => x.Actor == actor && x.CombatSlot == slot);
        if (prior != null)
        {
            if (prior.Item.ItemType.GuidHash != expected) return "That stack has moved.";
            if (prior.HasUnit(em.GetBuffer<InventoryBuffer>(pack, true)))
            {
                // The same unit can receive the next native use request. Holding it for
                // safe return is inventory bookkeeping, not a cooldown on any item.
                if (!em.Exists(prior.Request)) Submit(em, prior, from);
                return null;
            }
            pending.Remove(prior);
        }
        var row = em.GetBuffer<InventoryBuffer>(storage, true)[slot];
        if (row.Amount <= 0 || row.ItemType.GuidHash != expected) return "That stack has moved.";
        var game = world.GetExistingSystemManaged<GameDataSystem>();
        if (!game.ItemHashLookupMap.TryGetValue(row.ItemType, out var item) || (item.ItemCategory & ItemCategory.Weapon) != 0)
            return "That item cannot be activated here.";
        if (item.ItemType == ItemType.Equippable && em.HasComponent<NetworkId>(storage))
        {
            var equip = em.CreateEntity(ComponentType.ReadWrite<FromCharacter>(), ComponentType.ReadWrite<EquipItemFromInventoryEvent>());
            em.SetComponentData(equip, from);
            em.SetComponentData(equip, new EquipItemFromInventoryEvent { FromInventory = em.GetComponentData<NetworkId>(storage), SlotIndex = slot });
            return null;
        }
        if (item.ItemType is ItemType.Stackable or ItemType.ItemBuilding) return null;

        // UseItemEvent addresses only the ordinary inventory. Hand exactly one unit to
        // the native action in an unlocked spare cell. A failed cast returns that unit.
        var bag = em.GetBuffer<InventoryBuffer>(pack, true);
        int unlocked = Math.Min(bag.Length, em.GetBuffer<InventoryInstanceElement>(actor, true)[0].Slots);
        int cell = -1;
        for (int i = 8; i < unlocked; i++) if (bag[i].Amount == 0) { cell = i; break; }
        if (cell < 0) return "Free one backpack slot to use this Combat item.";
        var combat = em.GetBuffer<InventoryBuffer>(storage);
        if (row.ItemEntity._Entity == Entity.Null)
        {
            if (!MovePlainUnit(combat, slot, em.GetBuffer<InventoryBuffer>(pack), cell, row.ItemType, 1))
                return "The Combat stack or backpack cell changed. Try again.";
        }
        else
        {
            // Preserve the actual instance and its attributes. A partial transfer of
            // an instance-backed stack cannot safely be represented by copying a row.
            if (row.Amount != 1) return "Move this item stack to the Harvest bar to use it.";
            var transfer = InventoryUtilitiesServer.TryMoveItem(em, game.ItemHashLookupMap, storage, slot, actor, cell,
                false, new Il2CppSystem.Nullable_Unboxed<int>(0), row.Amount);
            if ((int)transfer.Result > 1) return $"The item could not be prepared ({transfer.Result}).";
        }
        var unit = em.GetBuffer<InventoryBuffer>(pack, true)[cell];
        var remainder = em.GetBuffer<InventoryBuffer>(storage, true)[slot];
        ClassProbe.Events.LogInfo($"CombatItemPrepare actor={actor} slot={slot + 1} item={expected} before={row.Amount} combatAfter={remainder.Amount} packIndex={cell} staged={unit.Amount}");
        if (unit.Amount != 1 || unit.ItemType != row.ItemType || remainder.Amount != row.Amount - 1 ||
            (remainder.Amount > 0 && remainder.ItemType != row.ItemType))
            return "Inventory counts changed. The item-use request was cancelled.";
        var staged = new PendingUse(actor, slot, cell, unit, row.Amount);
        pending.Add(staged);
        Submit(em, staged, from);
        return null;
    }

    private static void Submit(EntityManager em, PendingUse staged, FromCharacter from)
    {
        staged.ReturnAt = UnityEngine.Time.realtimeSinceStartupAsDouble + 12;
        var use = em.CreateEntity(ComponentType.ReadWrite<FromCharacter>(), ComponentType.ReadWrite<UseItemEvent>());
        em.SetComponentData(use, from);
        em.SetComponentData(use, new UseItemEvent { SlotIndex = staged.PackSlot });
        staged.Request = use;
        ClassProbe.Events.LogInfo($"Native item request slot={staged.CombatSlot + 1} item={staged.Item.ItemType.GuidHash} pack={staged.PackSlot} utc={DateTime.UtcNow:O}");
    }

    private static void EnterWorld(World world)
    {
        if (activeWorld == world.Pointer) return;
        pending.Clear();
        stores.Clear();
        lastSnapshot.Clear();
        changedOwners.Clear();
        indexed = itemPrefabsReady = false;
        NativeConsumableFeedback.Clear();
        activeWorld = world.Pointer;
    }

    internal static void Tick(World world)
    {
        EnterWorld(world);
        if (!itemPrefabsReady && world.GetExistingSystemManaged<PrefabCollectionSystem>() is { GameDataInitialized: true })
        {
            NativeConsumableFeedback.IndexItems(world.EntityManager);
            itemPrefabsReady = true;
        }
        NativeConsumableFeedback.Tick(world);
        if (pending.Count == 0) return;
        var em = world.EntityManager;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            var use = pending[i];
            if (em.Exists(use.Actor) && InventoryUtilities.TryGetInventoryEntity(em, use.Actor, out var pack))
            {
                var bag = em.GetBuffer<InventoryBuffer>(pack, true);
                if (use.PackSlot < bag.Length)
                {
                    var row = bag[use.PackSlot];
                    if (row.Amount == 1 && row.ItemType == use.Item.ItemType && row.ItemEntity._Entity == use.Item.ItemEntity._Entity)
                    {
                        if (em.Exists(use.Request) || UnityEngine.Time.realtimeSinceStartupAsDouble < use.ReturnAt) continue;
                        if (use.Item.ItemEntity._Entity == Entity.Null && Find(world, use.Actor, out var destination))
                            MovePlainUnit(em.GetBuffer<InventoryBuffer>(pack), use.PackSlot,
                                em.GetBuffer<InventoryBuffer>(destination), use.CombatSlot, row.ItemType, use.Before);
                        else if (use.Item.ItemEntity._Entity != Entity.Null)
                            Move(world, use.Actor, true, use.CombatSlot, use.PackSlot, row.ItemType.GuidHash);
                    }
                    if (Find(world, use.Actor, out var storage))
                    {
                        var combat = em.GetBuffer<InventoryBuffer>(storage, true)[use.CombatSlot];
                        var staged = em.GetBuffer<InventoryBuffer>(pack, true)[use.PackSlot];
                        int remaining = combat.ItemType == use.Item.ItemType ? combat.Amount : 0;
                        int atSource = staged.ItemType == use.Item.ItemType ? staged.Amount : 0;
                        ClassProbe.Events.LogInfo($"CombatItemFinish actor={use.Actor} slot={use.CombatSlot + 1} item={use.Item.ItemType.GuidHash} before={use.Before} combatAfter={remaining} packIndex={use.PackSlot} packAfter={atSource}");
                    }
                }
            }
            pending.RemoveAt(i);
            if (em.Exists(use.Actor)) Notify(world, use.Actor);
        }
    }
}
