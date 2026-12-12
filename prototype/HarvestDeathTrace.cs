using ProjectM;
using System.Collections.Generic;
using ProjectM.Network;
using ProjectM.Scripting;
using ProjectM.Shared;
using Stunlock.Core;
using HarmonyLib;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

namespace ClassV1.Probe;

public static partial class HarvestTrial
{
    private static double nextExpiryCheck;
#if CLASSV1_DEV
    private const float TreeRadius = 12f;
    private static readonly double[] AfterDeathSeconds = { 0, 0.25, 1, 3 };
    private static readonly List<(Entity Actor, Trial Trial, double Until)> Closing = new();
    private static double nextFallSample = double.PositiveInfinity;

    private sealed class TreeTrace
    {
        public float3 Position;
        public PrefabGUID Item;
        public int Hits, FirstGround, BeforeHitGround, Samples;
        public int? BeforeHitInventory;
        public double? DeathObserved;
        public bool Block, SeenByYieldSystem, LastHitLethal;
        public bool Complete => Samples == AfterDeathSeconds.Length;
    }

    private static int? InventoryWood(EntityManager em, ServerGameManager game, Entity actor) =>
        InventoryCount(em, game, actor, Wood);

    private static int? InventoryCount(EntityManager em, ServerGameManager game, Entity actor, PrefabGUID item) =>
        em.Exists(actor) && InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack)
            ? game.GetInventoryItemCount(pack, item) : null;

    private static void RecordTreeHit(EntityManager em, ServerGameManager game, Entity actor, Trial trial, StatChangeEvent hit, PrefabGUID item)
    {
        if (!trial.Targets.TryGetValue(hit.Entity, out var tree))
        {
            tree = new TreeTrace { Block = trial.Block, Item = item, Position = em.HasComponent<Translation>(hit.Entity)
                ? em.GetComponentData<Translation>(hit.Entity).Value : trial.Origin };
            trial.Targets.Add(hit.Entity, tree);
        }
        if (tree.DeathObserved.HasValue) return;
        nextFallSample = 0;
        tree.LastHitLethal = em.HasComponent<Health>(hit.Entity) &&
            em.GetComponentData<Health>(hit.Entity).Value + hit.Change <= 0;
        tree.BeforeHitGround = GroundCount(em, tree.Position, TreeRadius, tree.Item);
        tree.BeforeHitInventory = InventoryCount(em, game, actor, tree.Item);
        if (++tree.Hits == 1) tree.FirstGround = tree.BeforeHitGround;
        ClassProbe.Events.LogInfo($"HarvestTreeHit actor={actor} target={hit.Entity} item={tree.Item.GuidHash} source={hit.Source} hit={tree.Hits} time={game.ServerTime:F3} beforeGround={tree.BeforeHitGround} beforeInventory={tree.BeforeHitInventory}");
    }

    private static void KeepPendingFalls(EntityManager em, Entity actor, Trial trial, double now)
    {
        if (trial.Targets.Count == 0) return;
        var pending = new Trial();
        foreach (var (target, tree) in trial.Targets)
            if (!tree.Complete && (tree.DeathObserved.HasValue || tree.LastHitLethal || DeadOrGone(em, target)))
                pending.Targets.Add(target, tree);
        if (pending.Targets.Count > 0) Closing.Add((actor, pending, now + 5));
    }

    private static IEnumerable<KeyValuePair<Entity, Trial>> Observers()
    {
        foreach (var pair in Active) yield return pair;
        foreach (var entry in Closing) yield return new(entry.Actor, entry.Trial);
    }
    private static bool HasPendingFalls => Closing.Count != 0;
#else
    private static bool HasPendingFalls => false;
#endif

    // The native query selects dead, unhandled resource nodes. Its drops can be
    // queued for later playback, so also measure on subsequent server ticks.
    [HarmonyPrefix, HarmonyPatch(typeof(YieldResourcesSystem_Dead), nameof(YieldResourcesSystem_Dead.OnUpdate))]
    private static void BeforeDeathYield(YieldResourcesSystem_Dead __instance)
    {
        if (Active.Count == 0 && !HasPendingFalls && !impacts.Any) return;
        var world = __instance.World;
        CheckWorld(world);
        var query = __instance._Query;
        if (query.IsEmptyIgnoreFilter) return;
        var em = __instance.EntityManager;
#if CLASSV1_DEV
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
#endif
        var nodes = query.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var target in nodes)
            {
                var dead = em.GetComponentData<Dead>(target);
                var owner = PlayerOwner(em, dead.Killer);
                if (owner == Entity.Null) owner = PlayerOwner(em, dead.KillerSource);
#if CLASSV1_DEV
                foreach (var (actor, trial) in Observers())
                {
                    if (!trial.Targets.TryGetValue(target, out var tree) || tree.SeenByYieldSystem) continue;
                    tree.SeenByYieldSystem = true;
                    tree.DeathObserved ??= game.ServerTime;
                    nextFallSample = 0;
                    int remaining = 0;
                    foreach (var entry in em.GetBuffer<YieldResourcesOnDamageTaken>(target, true))
                        if (entry.ItemType.GuidHash == tree.Item.GuidHash) remaining += entry.Amount - entry.AmountTaken;
                    ClassProbe.Events.LogInfo($"HarvestDeathYield actor={actor} target={target} killer={dead.Killer} source={dead.KillerSource} playerOwner={owner} timeOfDeath={dead.ServerTimeOfDeath:F3} item={tree.Item.GuidHash} remaining={remaining}");
                    SampleTree(em, game, actor, target, tree, "before-native-death-yield", game.ServerTime);
                }
#endif
                if (impacts.WasCombat(target, owner, dead.KillerSource, dead.ServerTimeOfDeath))
                    SuppressDeathYield(em, target, owner);
            }
        }
        finally { nodes.Dispose(); }
    }

    private static bool IsResourceNode(EntityManager em, Entity target) =>
        em.HasComponent<EntityCategory>(target) && em.GetComponentData<EntityCategory>(target).MainCategory == MainEntityCategory.Resource;

    private static void SuppressDeathYield(EntityManager em, Entity target, Entity killer)
    {
        // This is the dead instance, immediately before its native payout job.
        var yields = em.GetBuffer<YieldResourcesOnDamageTaken>(target);
#if CLASSV1_DEV
        foreach (var row in yields)
            ClassProbe.Events.LogInfo($"CombatNodePayout actor={killer} target={target} item={row.ItemType.GuidHash} withheld={row.Amount - row.AmountTaken}");
#endif
        yields.Clear();
        if (!em.HasBuffer<DropTableBuffer>(target)) return;
        var tables = em.GetBuffer<DropTableBuffer>(target);
        for (int i = tables.Length - 1; i >= 0; i--)
            if (tables[i].DropTrigger is DropTriggerType.OnDeath or DropTriggerType.OnDestroy)
                tables.RemoveAt(i);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ServerBootstrapSystem), nameof(ServerBootstrapSystem.OnUpdate))]
    private static void ObserveFalls(ServerBootstrapSystem __instance)
    {
        CombatInventory.Tick(__instance.World);
        if (Active.Count == 0 && !HasPendingFalls && !impacts.Any) return;
        var world = __instance.World;
        CheckWorld(world);
        if (Active.Count == 0 && !HasPendingFalls && !impacts.Any) return;
        var em = __instance.EntityManager;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        double now = game.ServerTime;
        if (now >= nextExpiryCheck)
        {
            nextExpiryCheck = now + 0.5;
            impacts.Prune(now);
            foreach (var (actor, trial) in Active)
            {
                if (!SeparateKey.TryRecipient(em, actor, out var user) || !user.IsConnected ||
                    (trial.Block && !em.Exists(trial.YieldBuff)) || (!trial.Session && now - trial.Started >= WindowSeconds) ||
                    (trial.Session && trial.Block && (!em.HasComponent<Equipment>(actor) ||
                     em.GetComponentData<Equipment>(actor).WeaponSlot.SlotEntity._Entity != trial.LockedWeapon)))
                    Expired.Add(actor);
#if CLASSV1_DEV
                else if (trial.Session && trial.TrackYield && now - trial.Started >= WindowSeconds && now - trial.LastHit > 5)
                {
                    if (trial.Targets.Count > 0) ResetMeasurements(em, game, actor, trial);
                    else trial.Started = now;
                }
#endif
            }
            foreach (var actor in Expired)
            {
                if (!Active.Remove(actor, out var trial)) continue;
                ClassPlateCommand.ModeChanged(world, actor, 0);
                if (em.HasComponent<PlayerCharacter>(actor) && (!SeparateKey.TryRecipient(em, actor, out var watcher) || !watcher.IsConnected))
                    ClassPlateCommand.ForgetViewer(em.GetComponentData<PlayerCharacter>(actor).UserEntity);
                Finish(em, game, actor, trial);
                if (trial.Session && SeparateKey.TryRecipient(em, actor, out var user) && user.IsConnected &&
                    InventoryUtilities.TryGetInventoryEntity(em, actor, out _) && em.HasComponent<Translation>(actor))
                {
                    var harvest = StartTrial(em, game, actor, false, true)!;
                    harvest.ReadyAt = now + ClassModeState.Cooldown;
                    Active[actor] = harvest;
                    SendMode(em, user, new(false, harvest.ReadyAt), now);
                }
            }
            Expired.Clear();
        }
#if CLASSV1_DEV
        for (int i = Closing.Count - 1; i >= 0; i--)
            if (Closing[i].Until < now) Closing.RemoveAt(i);
        if (now < nextFallSample) return;
        nextFallSample = double.PositiveInfinity;
        foreach (var (actor, trial) in Observers())
        foreach (var (target, tree) in trial.Targets)
        {
            if (tree.Complete) continue;
            if (!tree.DeathObserved.HasValue)
            {
                if (!DeadOrGone(em, target) && !em.HasComponent<Dead>(target))
                {
                    // The native death event wakes this immediately; only despawns need a fallback.
                    nextFallSample = System.Math.Min(nextFallSample, now + .25);
                    continue;
                }
                tree.DeathObserved = now;
                ClassProbe.Events.LogInfo($"HarvestFallObserved actor={actor} target={target} exists={em.Exists(target)} time={now:F3}");
            }
            double elapsed = now - tree.DeathObserved.Value;
            if (elapsed < AfterDeathSeconds[tree.Samples])
            {
                nextFallSample = System.Math.Min(nextFallSample, tree.DeathObserved.Value + AfterDeathSeconds[tree.Samples]);
                continue;
            }
            SampleTree(em, game, actor, target, tree, "after-fall", now);
            // A delayed frame is one real observation, even if it passes several deadlines.
            do { tree.Samples++; }
            while (!tree.Complete && elapsed >= AfterDeathSeconds[tree.Samples]);
            if (!tree.Complete) nextFallSample = System.Math.Min(nextFallSample, tree.DeathObserved.Value + AfterDeathSeconds[tree.Samples]);
        }
#endif
    }

#if CLASSV1_DEV
    private static void SampleTree(EntityManager em, ServerGameManager game, Entity actor, Entity target,
        TreeTrace tree, string stage, double now)
    {
        int ground = GroundCount(em, tree.Position, TreeRadius, tree.Item);
        int? inventory = InventoryCount(em, game, actor, tree.Item);
        ClassProbe.Events.LogInfo(System.FormattableString.Invariant(
            $"HarvestTreeSample actor={actor} target={target} item={tree.Item.GuidHash} block={tree.Block} stage={stage} time={now:F3} sinceFall={now - tree.DeathObserved:F3} hit={tree.Hits} yieldSystemSeen={tree.SeenByYieldSystem} ground={ground} sinceFirstGround={ground - tree.FirstGround} sinceLastHitGround={ground - tree.BeforeHitGround} inventory={inventory} sinceLastHitInventory={inventory - tree.BeforeHitInventory}"));
    }
#endif
}
