using System;
using System.Collections.Generic;
using ProjectM;
using ProjectM.Network;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

// Read only the player's native cast entities. Items without a running native
// cooldown never acquire a timer from the Combat bar.
internal static class NativeConsumableFeedback
{
    private sealed record Cast(Entity Actor, int Item, Entity Group, Entity Ability, double Started)
    {
        public double ReportedEnd;
#if CLASSV1_DEV
        public string? Buffs;
        public double NextBuffSample;
#endif
    }

    private static readonly List<Cast> casts = new();
    private static readonly Dictionary<int, int> itemForGroup = new();

    internal static void Clear() { casts.Clear(); itemForGroup.Clear(); }

    internal static void IndexItems(EntityManager em)
    {
        var query = em.CreateEntityQuery(new EntityQueryDesc {
            All = new[] { ComponentType.ReadOnly<Prefab>(), ComponentType.ReadOnly<ItemData>(),
                ComponentType.ReadOnly<PrefabGUID>(), ComponentType.ReadOnly<CastAbilityOnConsume>() },
            Options = EntityQueryOptions.IncludePrefab
        });
        var items = query.ToEntityArray(Allocator.Temp);
        query.Dispose();
        try
        {
            foreach (var item in items)
            {
                int group = em.GetComponentData<CastAbilityOnConsume>(item).AbilityGuid.GuidHash;
                int id = em.GetComponentData<PrefabGUID>(item).GuidHash;
                // A shared cast only identifies a specific item when the native
                // cast instance tells us which item was used.
                if (itemForGroup.TryGetValue(group, out var other) && other != id) id = 0;
                itemForGroup[group] = id;
            }
        }
        finally { items.Dispose(); }
    }

    internal static void Started(World world, AbilityCastStartedEvent start, int group)
    {
        var em = world.EntityManager;
        int item = em.HasComponent<AbilityGroupConsumeItemOnCast>(start.AbilityGroup)
            ? em.GetComponentData<AbilityGroupConsumeItemOnCast>(start.AbilityGroup).ConsumableId.GuidHash : 0;
        if (item == 0 && (!itemForGroup.TryGetValue(group, out item) || item == 0)) return;
        if (!SeparateKey.TryRecipient(em, start.Character, out var user) || !user.IsConnected) return;
        double now = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager().ServerTime;
        casts.RemoveAll(x => x.Actor == start.Character && x.Item == item);
        casts.Add(new(start.Character, item, start.AbilityGroup, start.Ability, now));
#if CLASSV1_DEV
        if (ClassProbe.TracePlaytests)
        {
            FixedString512Bytes notice = $"[CLSITEMCAST] {item}";
            ServerChatUtils.SendSystemMessageToClient(em, user, ref notice);
            ClassProbe.Events.LogInfo($"Native consumable cast item={item} group={group} combat={HarvestTrial.WeaponLocked(start.Character)} utc={DateTime.UtcNow:O}");
        }
#endif
    }

    internal static void Tick(World world)
    {
        if (casts.Count == 0) return;
        var em = world.EntityManager;
        double now = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager().ServerTime;
        for (int i = casts.Count - 1; i >= 0; i--)
        {
            var cast = casts[i];
            if (!SeparateKey.TryRecipient(em, cast.Actor, out var user) || !user.IsConnected)
            { casts.RemoveAt(i); continue; }
            double end = Math.Max(EndsAt(em, cast.Ability), EndsAt(em, cast.Group));
            if (double.IsFinite(end) && end > now && end != cast.ReportedEnd)
            {
                cast.ReportedEnd = end;
                FixedString512Bytes timer = FormattableString.Invariant($"[CLSITEMCD] {cast.Item} {now:R} {end:R}");
                ServerChatUtils.SendSystemMessageToClient(em, user, ref timer);
                ClassProbe.Events.LogInfo($"Native consumable cooldown item={cast.Item} remaining={end-now:F3}");
            }
#if CLASSV1_DEV
            // Capture the game-owned buff list around the cast for comparison with
            // the stock client's displayed rows. Other simultaneous buffs can appear.
            if (ClassProbe.TracePlaytests && now >= cast.NextBuffSample && em.HasBuffer<BuffBuffer>(cast.Actor))
            {
                cast.NextBuffSample = now + 0.10;
                var rows = em.GetBuffer<BuffBuffer>(cast.Actor, true);
                var ids = new int[rows.Length];
                for (int k = 0; k < rows.Length; k++) ids[k] = rows[k].PrefabGuid.GuidHash;
                Array.Sort(ids);
                string observed = string.Join(",", ids);
                if (cast.Buffs != observed)
                {
                    cast.Buffs = observed;
                    ClassProbe.Events.LogInfo($"Native buffs around item={cast.Item} age={now-cast.Started:F2} ids=[{observed}]");
                }
            }
#endif
            if (now - cast.Started >= 5 && end <= now &&
                (!em.HasComponent<AbilityBar_Shared>(cast.Actor) ||
                 !em.GetComponentData<AbilityBar_Shared>(cast.Actor).SyncedIsCasting ||
                 em.GetComponentData<AbilityBar_Shared>(cast.Actor).CastAbility._Entity != cast.Ability))
                casts.RemoveAt(i);
        }
    }

    private static double EndsAt(EntityManager em, Entity entity) =>
        em.Exists(entity) && em.HasComponent<AbilityCooldownState>(entity)
            ? em.GetComponentData<AbilityCooldownState>(entity).CooldownEndTime : 0;
}
