using System.Collections.Generic;
using System.Runtime.InteropServices;
using HarmonyLib;
using ProjectM;
using ProjectM.Shared;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

public static partial class HarvestTrial
{
    // Identifies our native Set modifier if a world is saved in Combat.
    private const int CombatYieldPriority = 1731;
    private static readonly int YieldOffset = Marshal.OffsetOf<VampireSpecificAttributes>(
        nameof(VampireSpecificAttributes.ResourceYieldModifier)).ToInt32();

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.ServerLoadingCompleted))]
    private static void RestoreSavedHarvest(ServerBootstrapSystem __instance)
    {
        var em = __instance.EntityManager;
        var query = em.CreateEntityQuery(new EntityQueryDesc {
            All = new[] { ComponentType.ReadOnly<PlayerCharacter>(), ComponentType.ReadOnly<VampireSpecificAttributes>() },
            Options = EntityQueryOptions.IncludeDisabledEntities
        });
        try
        {
            var players = query.ToEntityArray(Allocator.Temp);
            try { foreach (var actor in players) RestoreSavedYield(em, actor); }
            finally { players.Dispose(); }
        }
        finally { query.Dispose(); }
    }

    private static unsafe void RestoreSavedYield(EntityManager em, Entity actor)
    {
        if (!em.HasComponent<VampireSpecificAttributes>(actor)) return;
        var field = new ModifiableFieldId(ComponentType.ReadOnly<VampireSpecificAttributes>().TypeIndex, YieldOffset);
        var key = new ModifiableKey(ref actor, ref field);
        var system = em.World.GetExistingSystemManaged<ModificationSystem>();
        var registry = system.Registry;
        if (!registry.TryGetEntry(ref key, ref registry._FloatEntries, out var entry)) return;

        // Older builds excluded the buff from saves. V Rising retained its Set -1
        // modifier with a null source. Preserve the base and every other modifier.
        List<ModificationId>? orphaned = null;
        var rows = entry.GetEnumerator();
        var data = rows._DataList.AsArray();
        while (rows.MoveNext())
        {
            // Interop exposes Current as a by-ref return. Read the native value at that index.
            var row = data[rows._CurrentIndex].Data;
            if (row.ModType != ModificationType.Set || row.ModValue != TestYield) continue;
            if (row.Source == Entity.Null && row.Priority is 0 or CombatYieldPriority)
                (orphaned ??= new()).Add(row.Id);
            else if (row.Priority == CombatYieldPriority && em.HasComponent<Stunlock.Core.PrefabGUID>(row.Source) &&
                     em.GetComponentData<Stunlock.Core.PrefabGUID>(row.Source) == StatBuff &&
                     !em.HasComponent<DestroyTag>(row.Source))
                DestroyUtility.Destroy(em, row.Source, DestroyDebugReason.TryRemoveBuff);
        }
        if (orphaned == null) return;
        var unitStats = ModifyUnitStats.Create(ref *system.CheckedState());
        unitStats.UpdateLookups(ref *system.CheckedState());
        foreach (var id in orphaned)
        {
            var modifier = new ModifyUnitStatBuff_DOTS { StatType = UnitStatType.ResourceYield,
                AttributeCapType = AttributeCapType.Uncapped, Id = id };
            unitStats.Remove(ref registry, ref modifier, actor);
        }
        ClassProbe.Events.LogInfo($"Restored Harvest yield for {actor}: removed {orphaned.Count} orphaned Combat modifiers, effective yield {ReadYield(em, actor)}.");
    }
}
