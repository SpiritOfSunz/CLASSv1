using HarmonyLib;
using ProjectM;
using ProjectM.Gameplay.Systems;
using Unity.Entities;

namespace ClassV1.Probe;

public static partial class CombatInventory
{
    [HarmonyPostfix, HarmonyPatch(typeof(OnDeathSystem), nameof(OnDeathSystem.DropInventoryOnDeath))]
    private static void FinishCombatDeath(OnDeathSystem __instance)
    {
        var victims = __instance._DropInventoryOnDeathEntities;
        var em = __instance.EntityManager;
        for (int i = 0; i < victims.Length; i++)
        {
            var actor = victims[i];
            if (!em.HasComponent<PlayerCharacter>(actor) || !Find(__instance.World, actor, out _)) continue;
            if (pending.Count != 0 && InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack))
            {
                var slots = em.GetBuffer<InventoryBuffer>(pack, true);
                // A staged consumable can drop with the backpack. Retire its return
                // request before another stack of that item can occupy the same slot.
                pending.RemoveAll(use => use.Actor == actor && !use.HasUnit(slots));
            }
            Notify(__instance.World, actor);
        }
    }
}
