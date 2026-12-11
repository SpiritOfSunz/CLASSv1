using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Gameplay.Systems;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

public static partial class CombatInventory
{
    // This stock system counts only inventory instance zero. Supply a read-only
    // combined view during its synchronous update so native item weights, coin
    // resistance and rounding apply to the whole load exactly once.
    private static readonly HashSet<Entity> buffOwners = new();
    private static readonly List<Entity> buffViews = new();
    private static readonly List<(Entity Actor, InventoryInstanceElement Primary)> primaryLinks = new();

    private static void ResetCarriedBuffViews()
    {
        buffOwners.Clear();
        buffViews.Clear();
        primaryLinks.Clear();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BuffByItemCategoryCountSystem), nameof(BuffByItemCategoryCountSystem.OnUpdate))]
    private static void BeginCarriedBuffCount(BuffByItemCategoryCountSystem __instance)
    {
        if (activeWorld != __instance.World.Pointer || stores.Count == 0) return;
        var changes = __instance.__query_342315205_0;
        var bagChanges = __instance.__query_342315205_1;
        if (changes.IsEmptyIgnoreFilter && bagChanges.IsEmptyIgnoreFilter) return;

        var em = __instance.EntityManager;
        buffOwners.Clear();
        if (!changes.IsEmptyIgnoreFilter)
        {
            var events = changes.ToComponentDataArray<InventoryChangedEvent>(Allocator.Temp);
            try
            {
                foreach (var change in events)
                    if (em.HasComponent<InventoryConnection>(change.InventoryEntity))
                        buffOwners.Add(em.GetComponentData<InventoryConnection>(change.InventoryEntity).InventoryOwner);
            }
            finally { events.Dispose(); }
        }
        if (!bagChanges.IsEmptyIgnoreFilter)
        {
            var events = bagChanges.ToComponentDataArray<BagEquipUpdateBuffByItemCategoryCountEvent>(Allocator.Temp);
            try { foreach (var change in events) buffOwners.Add(change.Target); }
            finally { events.Dispose(); }
        }
        foreach (var actor in buffOwners)
            if (stores.TryGetValue(actor, out var storage) && Owned(em, storage, actor))
                IncludeCarriedStacks(em, actor, storage);
    }

    private static void IncludeCarriedStacks(EntityManager em, Entity actor, Entity storage)
    {
        if (!InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack) || pack == storage) return;
        var combat = em.GetBuffer<InventoryBuffer>(storage, true);
        int first = 0;
        while (first < combat.Length && combat[first].Amount <= 0) first++;
        if (first == combat.Length) return;

        int index = primaryLinks.Count;
        if (index == buffViews.Count)
            buffViews.Add(em.CreateEntity(ComponentType.ReadWrite<Disabled>(), ComponentType.ReadWrite<InventoryBuffer>()));
        var view = em.GetBuffer<InventoryBuffer>(buffViews[index]);
        view.CopyFrom(em.GetBuffer<InventoryBuffer>(pack, true));
        combat = em.GetBuffer<InventoryBuffer>(storage, true);
        for (int i = first; i < combat.Length; i++)
            if (combat[i].Amount > 0) view.Add(combat[i]);
        var links = em.GetBuffer<InventoryInstanceElement>(actor);
        var primary = links[0];
        primaryLinks.Add((actor, primary));
        primary.ExternalInventoryEntity = buffViews[index];
        links[0] = primary;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(BuffByItemCategoryCountSystem), nameof(BuffByItemCategoryCountSystem.OnUpdate))]
    private static void EndCarriedBuffCount(BuffByItemCategoryCountSystem __instance)
    {
        var em = __instance.EntityManager;
        for (int i = 0; i < primaryLinks.Count; i++)
        {
            var (actor, original) = primaryLinks[i];
            if (em.HasBuffer<InventoryInstanceElement>(actor))
            {
                var links = em.GetBuffer<InventoryInstanceElement>(actor);
                links[0] = original;
            }
            em.GetBuffer<InventoryBuffer>(buffViews[i]).Clear();
        }
        primaryLinks.Clear();
    }
}
