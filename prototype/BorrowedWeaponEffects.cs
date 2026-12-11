using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Scripting;
using ProjectM.Shared;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

[HarmonyPatch]
internal static class BorrowedWeaponEffects
{
    private const int WhipIdle = -1005561637, WhipAttack = 935949254, FlameWhipAttack = -956620578;
    private static readonly HashSet<Entity> borrowedWhips = new();
    private static readonly Dictionary<Entity, Entity> suspended = new();
    private static IntPtr worldId;
    private static EntityQuery whipEffects, newBuffs;

    internal static void ChangeWorld()
    {
        borrowedWhips.Clear();
        suspended.Clear();
        worldId = IntPtr.Zero;
    }

    internal static bool TryEnter(EntityManager em, ServerGameManager game, Entity actor, WeaponKit weapon, out Entity owned)
    {
        owned = Entity.Null;
        // Daggers carry real gameplay stacks. The Whip's equip effect hides the
        // idle weapon animation, while its attacks create their own display buff.
        if (weapon != ClassRoster.Daggers) return true;
        var effect = new PrefabGUID(747589337);
        if (game.HasBuff(actor, effect)) return true;
        if (!game.TryInstantiateBuffEntityImmediate(actor, actor, effect, out owned)) return false;
        if (!em.HasComponent<PersistenceV2.DontSaveEntity>(owned)) em.AddComponent<PersistenceV2.DontSaveEntity>(owned);
        return true;
    }

    internal static void Enter(World world, Entity actor, WeaponClass kit)
    {
        if (kit.SecondaryWeapon != ClassRoster.Whip && kit.ThirdWeapon != ClassRoster.Whip) return;
        borrowedWhips.Add(actor);
        // Also handle characters last saved with the previous version's idle effect.
        Release(world.EntityManager, FindBuff(world.EntityManager, actor, WhipIdle));
    }

    internal static void Leave(EntityManager em, ServerGameManager game, Entity actor)
    {
        borrowedWhips.Remove(actor);
        if (suspended.Remove(actor)) RestoreWhip(em, game, actor);
    }

    // An equipped Whip normally hides its animated hand between Whip casts.
    // Lend that hand to a borrowed weapon for exactly the native cast.
    internal static void CastStarted(World world, AbilityCastStartedEvent cast, WeaponClass? kit, int group)
    {
        if (kit?.MainWeapon != ClassRoster.Whip) return;
        if (WeaponClasses.VisualFamily(group) is not { } family || !WeaponClasses.UsesVisual(kit, family)) return;
        var em = world.EntityManager;
        var idle = FindBuff(em, cast.Character, WhipIdle);
        // A preceding Whip animation can still be finishing when the next cast begins.
        suspended[cast.Character] = cast.Ability;
        Release(em, idle);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(AbilityBarUtility), nameof(AbilityBarUtility.DestroyEvents))]
    private static void EndCasts(EntityManager __0, ref EventQueries __1)
    {
        if (suspended.Count == 0 || __0.World.Pointer != worldId) return;
        var query = __1.RemoveAbilityCastEndedEventQuery;
        if (query.IsEmptyIgnoreFilter) return;
        var ends = query.ToComponentDataArray<AbilityCastEndedEvent>(Allocator.Temp);
        try
        {
            foreach (var end in ends)
                if (suspended.TryGetValue(end.Character, out var ability) && ability == end.Ability)
                {
                    suspended.Remove(end.Character);
                    RestoreWhip(__0, __0.World.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager(), end.Character);
                }
        }
        finally { ends.Dispose(); }
    }

    private static void RestoreWhip(EntityManager em, ServerGameManager game, Entity actor)
    {
        if (!em.HasComponent<Equipment>(actor) || !WeaponClasses.TryEquipment(em.World, em.GetComponentData<Equipment>(actor).WeaponSlot.SlotId, out var equipped) ||
            equipped.WeaponType != WeaponType.Whip || FindBuff(em, actor, WhipIdle) != Entity.Null ||
            FindBuff(em, actor, WhipAttack) != Entity.Null || FindBuff(em, actor, FlameWhipAttack) != Entity.Null) return;
        game.TryInstantiateBuffEntityImmediate(actor, actor, new PrefabGUID(WhipIdle), out _);
    }

    private static Entity FindBuff(EntityManager em, Entity actor, int id)
    {
        if (em.HasBuffer<BuffBuffer>(actor))
            foreach (var buff in em.GetBuffer<BuffBuffer>(actor, true))
                if (buff.PrefabGuid.GuidHash == id && em.Exists(buff.Entity) && !em.HasComponent<DestroyTag>(buff.Entity)) return buff.Entity;
        return Entity.Null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(BuffSystem_Spawn_Server), nameof(BuffSystem_Spawn_Server.OnUpdate))]
    private static void OnBuffSpawn(BuffSystem_Spawn_Server __instance)
    {
        if (borrowedWhips.Count == 0 && suspended.Count == 0) return;
        var em = __instance.EntityManager;
        if (worldId != __instance.World.Pointer) return;
        if (suspended.Count != 0 && !newBuffs.IsEmptyIgnoreFilter)
        {
            var buffs = newBuffs.ToEntityArray(Allocator.Temp);
            try
            {
                foreach (var entity in buffs)
                    if (em.GetComponentData<PrefabGUID>(entity).GuidHash == WhipIdle &&
                        suspended.ContainsKey(em.GetComponentData<Buff>(entity).Target)) Release(em, entity);
            }
            finally { buffs.Dispose(); }
        }
        if (borrowedWhips.Count == 0 || whipEffects.IsEmptyIgnoreFilter) return;
        var spawned = whipEffects.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var entity in spawned) PrepareWhipAttack(em, entity);
        }
        finally { spawned.Dispose(); }
    }

    private static void PrepareWhipAttack(EntityManager em, Entity entity)
    {
        if (em.GetComponentData<PrefabGUID>(entity).GuidHash is not (WhipAttack or FlameWhipAttack) ||
            !borrowedWhips.Contains(em.GetComponentData<Buff>(entity).Target)) return;
        // Keep the original show animation and lifetime. Its cleanup may
        // re-hide a real Whip, but the borrower will be holding another item.
        var rows = em.GetBuffer<ApplyBuffOnGameplayEvent>(entity);
        for (int i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (row.Buff0.GuidHash == WhipIdle) row.Buff0 = default;
            if (row.Buff1.GuidHash == WhipIdle) row.Buff1 = default;
            if (row.Buff2.GuidHash == WhipIdle) row.Buff2 = default;
            if (row.Buff3.GuidHash == WhipIdle) row.Buff3 = default;
            rows[i] = row;
        }
    }

    internal static void Initialize(World world)
    {
        ChangeWorld();
        worldId = world.Pointer;
        newBuffs = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SpawnTag>(), ComponentType.ReadOnly<Buff>(), ComponentType.ReadOnly<PrefabGUID>());
        whipEffects = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<SpawnTag>(), ComponentType.ReadOnly<Buff>(),
            ComponentType.ReadOnly<PrefabGUID>(), ComponentType.ReadOnly<ApplyBuffOnGameplayEvent>(), ComponentType.ReadOnly<RemoveBuffOnGameplayEventEntry>());
    }

    internal static void Release(EntityManager em, Entity effect)
    {
        if (effect != Entity.Null && em.Exists(effect) && !em.HasComponent<DestroyTag>(effect))
            DestroyUtility.Destroy(em, effect, DestroyDebugReason.TryRemoveBuff);
    }
}
