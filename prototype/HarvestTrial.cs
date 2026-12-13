using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Gameplay.Systems;
using ProjectM.Network;
using ProjectM.Scripting;
using ProjectM.Shared;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using VampireCommandFramework;

namespace ClassV1.Probe;

[HarmonyPatch]
public static partial class HarvestTrial
{
#if CLASSV1_DEV
    private static readonly PrefabGUID Wood = new(-1593377811);
    private const float GroundRadius = 20;
#endif
    // An existing stat-only buff. Edit only the newly created trial instance.
    private static readonly PrefabGUID StatBuff = new(1774716596); // SetBonus_AllLeech_T09
    private const float TestYield = -1f;
    private const double WindowSeconds = 300;
    private sealed class Trial
    {
        public bool Block;
        public bool Session;
        public Entity LockedWeapon;
        public int LockedItem;
        public double ReadyAt;
        public bool HarvestControls => Session && !Block;
        public double Started;
        public Entity YieldBuff, SecondaryEffect, ThirdEffect;
#if CLASSV1_DEV
        public bool TrackYield;
        public double LastHit;
        public float3 Origin;
        public int InitialWood, InitialGround, Hits;
        public int? MarkedWood;
        public int MarkedGround, MarkedHits;
        public Entity MarkedTarget;
        public readonly Dictionary<Entity, TreeTrace> Targets = new();
#endif
    }

    private static readonly Dictionary<Entity, Trial> Active = new();
    private static ResourceImpacts<Entity> impacts = new();
    private static readonly List<Entity> Expired = new();
    private static IntPtr ownerWorld, querySystem;
    private static EntityQuery changes;

    internal static bool IsHarvesting(Entity actor) =>
        Active.TryGetValue(actor, out var trial) && trial.HarvestControls;

    internal static bool WeaponLocked(Entity actor) =>
        Active.TryGetValue(actor, out var trial) && trial.Session && trial.Block && trial.LockedWeapon != Entity.Null;

    internal static bool IsLockedItem(Entity actor, Entity item) =>
        item != Entity.Null && WeaponLocked(actor) && Active[actor].LockedWeapon == item;

    internal static WeaponClass? ActiveClass(World world, Entity actor)
    {
        var em = world.EntityManager;
        if (!WeaponLocked(actor) || !em.HasComponent<Equipment>(actor)) return null;
        var slot = em.GetComponentData<Equipment>(actor).WeaponSlot;
        return slot.SlotEntity._Entity == Active[actor].LockedWeapon ? WeaponClasses.ForItem(world, slot.SlotId) : null;
    }

    internal static bool UsingClass(World world, Entity actor, WeaponClass kit) => ActiveClass(world, actor) == kit;

    [Command("classmode", description: "Check your mode or switch between Harvest and Combat.")]
    public static void Mode(ChatCommandContext ctx, string action = "status", bool includeUnlocks = false)
    {
        if (action is not ("combat" or "harvest" or "status")) return;
        var world = WorldUtility.FindServerWorld();
        CheckWorld(world);
        var em = world.EntityManager;
        var actor = ctx.Event.SenderCharacterEntity;
        if (!em.Exists(actor) || !em.HasComponent<Translation>(actor) ||
            !InventoryUtilities.TryGetInventoryEntity(em, actor, out _)) return;
        CombatInventory.Ensure(world, actor);
        CombatInventory.Notify(world, actor);
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        var now = game.ServerTime;
        Active.TryGetValue(actor, out var old);
        if (old == null) RestoreSavedYield(em, actor);
#if CLASSV1_DEV
        if (old != null && !old.Session)
        {
            KeepPendingFalls(em, actor, old, now);
            Finish(em, game, actor, old);
            Active.Remove(actor);
            old = null;
        }
#endif
        var state = new ClassModeState(old?.Block ?? false, old?.ReadyAt ?? 0, old?.LockedItem ?? 0);
        var held = em.HasComponent<Equipment>(actor) ? em.GetComponentData<Equipment>(actor).WeaponSlot : default;
        bool change = action != "status" && (action == "combat") != state.Combat;
        if (change && (!state.CanSwitch(now) || (action == "combat" && (!em.Exists(held.SlotEntity._Entity) || WeaponClasses.ForItem(world, held.SlotId) == null))))
        {
            if (state.CanSwitch(now)) ctx.Reply("No class is registered for the equipped weapon. Equip a CLASSv1 main weapon in Harvest Mode.");
            ClassProbe.Events.LogInfo($"ModeDeclined actor={actor} requested={action} time={now:F3} readyAt={state.ReadyAt:F3}");
            SendMode(em, ctx.User, state, now, includeUnlocks);
            return;
        }
        if (old == null || change)
        {
            var next = change ? state.Switch(now, held.SlotId.GuidHash) : state;
            var trial = StartTrial(em, game, actor, next.Combat, true);
            if (trial == null)
            {
                ctx.Reply("The combat yield modifier is unavailable. Try again after the current stat buff clears.");
                SendMode(em, ctx.User, state, now, includeUnlocks);
                return;
            }
            if (next.Combat && WeaponClasses.ForItem(world, held.SlotId) is { } kit &&
                (!BorrowedWeaponEffects.TryEnter(em, game, actor, kit.SecondaryWeapon, out trial.SecondaryEffect) ||
                 !BorrowedWeaponEffects.TryEnter(em, game, actor, kit.ThirdWeapon, out trial.ThirdEffect)))
            {
                Finish(em, game, actor, trial);
                ctx.Reply($"The native weapon effects for {kit.Title} are unavailable. Try switching modes again.");
                SendMode(em, ctx.User, state, now, includeUnlocks);
                return;
            }
            if (!next.Combat && ActiveClass(world, actor) is { } previous && em.HasComponent<AbilityBar_Shared>(actor))
            {
                var bar = em.GetComponentData<AbilityBar_Shared>(actor);
                int pending = bar.ForceCastGroup.GuidHash;
                if (pending != 0 && previous.Kit.CooldownSlot(ExtraSkills.Recasts.TryGetValue(pending, out var opener) ? opener : (ExtraSkill)pending) != null)
                {
                    bar.ForceCastGroup = default;
                    em.SetComponentData(actor, bar);
                }
            }
            if (old != null)
            {
#if CLASSV1_DEV
                KeepPendingFalls(em, actor, old, now);
#endif
                Finish(em, game, actor, old);
            }
            trial.ReadyAt = next.ReadyAt;
            trial.LockedItem = next.Weapon;
            trial.LockedWeapon = next.Combat ? held.SlotEntity._Entity : Entity.Null;
            Active[actor] = trial;
            if (next.Combat && WeaponClasses.ForItem(world, held.SlotId) is { } selectedKit)
                BorrowedWeaponEffects.Enter(world, actor, selectedKit);
            state = next;
            ClassPlateCommand.ModeChanged(world, actor, next.Combat ? next.Weapon : 0);
            ClassProbe.Events.LogInfo($"ClassMode actor={actor} combat={state.Combat} time={now:F3} readyAt={state.ReadyAt:F3} weapon={next.Weapon} instance={trial.LockedWeapon}");
        }
        SendMode(em, ctx.User, state, now, includeUnlocks);
    }

    private static void SendMode(EntityManager em, User user, ClassModeState state, double now, bool includeUnlocks = false)
    {
        if (state.Combat && includeUnlocks)
        {
            var abilities = WeaponClasses.NativeAbilities(em.World, new PrefabGUID(state.Weapon));
            state = state with { SkillUnlocks = (abilities.HasFirst ? 1 : 0) | (abilities.HasSecond ? 2 : 0) };
        }
        FixedString512Bytes message = state.Encode(now);
        ServerChatUtils.SendSystemMessageToClient(em, user, ref message);
    }

#if CLASSV1_DEV
    [Command("classharvest", adminOnly: true, description: "Test wood yield: baseline, block, mark before a final hit, or off.")]
    public static void Set(ChatCommandContext ctx, string phase)
    {
        phase = phase.Trim().ToLowerInvariant();
        if (phase is not ("baseline" or "block" or "mark" or "off"))
        {
            ctx.Reply("Use .classharvest baseline, block, mark or off.");
            return;
        }
        var world = WorldUtility.FindServerWorld();
        CheckWorld(world);
        var em = world.EntityManager;
        var actor = ctx.Event.SenderCharacterEntity;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        if (phase == "mark")
        {
            if (!Active.TryGetValue(actor, out var current) || current.Targets.Count != 1 ||
                !InventoryUtilities.TryGetInventoryEntity(em, actor, out var pack))
            {
                ctx.Reply("Start a trial and hit one tree before marking its last swing.");
                return;
            }
            foreach (var target in current.Targets.Keys) current.MarkedTarget = target;
            if (current.Targets[current.MarkedTarget].Item.GuidHash != Wood.GuidHash) { ctx.Reply("The manual wood checkpoint needs an ordinary tree."); return; }
            if (DeadOrGone(em, current.MarkedTarget)) { ctx.Reply("That tree already fell."); return; }
            current.MarkedWood = game.GetInventoryItemCount(pack, Wood);
            current.MarkedGround = GroundWood(em, current.Origin);
            current.MarkedHits = current.Hits;
            ClassProbe.Events.LogInfo($"HarvestMark actor={actor} target={current.MarkedTarget} hits={current.Hits} wood={current.MarkedWood} ground={current.MarkedGround}");
            ctx.Reply("Checkpoint saved. Tap primary once. If the tree survives, mark again before the next tap.");
            return;
        }
        if (Active.TryGetValue(actor, out var session) && session.Session)
        {
            bool block = phase == "block";
            if (session.Block != block) Mode(ctx, block ? "combat" : "harvest");
            if (!Active.TryGetValue(actor, out session) || session.Block != block) return;
            if (phase == "off")
            {
                if (session.TrackYield) ctx.Reply(Summarize(em, game, actor, session));
                session.TrackYield = false;
                session.Targets.Clear();
                ctx.Reply("Yield measurements stopped.");
            }
            else if (!session.TrackYield)
            {
                BeginMeasurements(em, game, actor, session);
                ctx.Reply("Yield measurements started.");
            }
            return;
        }
        if (Active.Remove(actor, out var previous)) ctx.Reply(Finish(em, game, actor, previous));
        if (phase == "off") { ctx.Reply("Harvest test off. Normal harvesting is active."); return; }
        if (!em.Exists(actor) || !em.HasComponent<Translation>(actor) ||
            !InventoryUtilities.TryGetInventoryEntity(em, actor, out _))
        {
            ctx.Reply("Wait until your character and inventory are ready.");
            return;
        }
        var trial = StartTrial(em, game, actor, phase == "block", false);
        if (trial == null)
        {
            ctx.Reply("Yield test unavailable. Wait a moment and retry with the Iron Reaper and without the T9 leech set bonus.");
            return;
        }
        Active.Add(actor, trial);
        ctx.Reply($"Harvest {phase} started. Fell one isolated tree, leave the wood on the ground, wait five seconds, then use .classharvest off.");
    }
#endif

    private static Trial? StartTrial(EntityManager em, ServerGameManager game, Entity actor, bool block, bool session)
    {
        var trial = new Trial { Block = block, Session = session, Started = game.ServerTime };
        if (block && !TryApplyYield(em, game, actor, trial)) return null;
#if CLASSV1_DEV
        if (!session || ClassProbe.TracePlaytests) BeginMeasurements(em, game, actor, trial);
#endif
        return trial;
    }

    private static float ReadYield(EntityManager em, Entity actor) =>
        em.HasComponent<VampireSpecificAttributes>(actor)
            ? em.GetComponentData<VampireSpecificAttributes>(actor).ResourceYieldModifier._Value : float.NaN;

#if CLASSV1_DEV
    internal static void CheckTemplate(EntityManager em, PrefabCollectionSystem prefabs)
    {
        bool ready = prefabs._PrefabLookupMap.TryGetValue(StatBuff, out var prefab) &&
            em.HasComponent<Buff>(prefab) && em.HasBuffer<ModifyUnitStatBuff_DOTS>(prefab);
        ClassProbe.Events.LogInfo($"HarvestTemplate statBuff={StatBuff.GuidHash} ready={ready} requestedPlayerYield={TestYield}");
        CheckNodeTemplates(em, prefabs);
    }

    private static void CheckNodeTemplates(EntityManager em, PrefabCollectionSystem prefabs)
    {
        var samples = new Dictionary<int, string>();
        foreach (string name in new[] { "DT_Resource_Tree_General", "DT_Resource_Vein_Rock_General", "DT_Resource_Vein_Copper_General" })
            if (prefabs.SpawnableNameToPrefabGuidDictionary.TryGetValue(name, out var id)) samples[id.GuidHash] = name;
        var builder = new EntityQueryBuilder(Allocator.Temp);
        try
        {
            builder.AddAll(ComponentType.ReadOnly<Prefab>());
            builder.AddAll(ComponentType.ReadOnly<YieldResourcesOnDamageTaken>());
            builder.AddAll(ComponentType.ReadOnly<DropTableBuffer>());
            builder.WithOptions(EntityQueryOptions.IncludePrefab | EntityQueryOptions.IncludeDisabled);
            var query = em.CreateEntityQuery(ref builder);
            try
            {
                var nodes = query.ToEntityArray(Allocator.Temp);
                try
                {
                    foreach (var node in nodes)
                    {
                        foreach (var row in em.GetBuffer<DropTableBuffer>(node, true))
                            if (row.DropTrigger == DropTriggerType.YieldResourceOnDamageTaken &&
                                samples.Remove(row.DropTableGuid.GuidHash, out var table))
                                ClassProbe.Events.LogInfo($"HarvestNodeTemplate table={table} node={em.GetComponentData<PrefabGUID>(node).GuidHash} eligible={IsResourceNode(em, node)}");
                        if (samples.Count == 0) break;
                    }
                    ClassProbe.Events.LogInfo($"HarvestNodeAudit prefabCount={nodes.Length} unmatchedTables={string.Join(",", samples.Values)}");
                }
                finally { nodes.Dispose(); }
            }
            finally { query.Dispose(); }
        }
        finally { builder.Dispose(); }
    }
#endif

    private static bool TryApplyYield(EntityManager em, ServerGameManager game, Entity actor, Trial trial)
    {
        if (!em.HasComponent<VampireSpecificAttributes>(actor) || game.HasBuff(actor, StatBuff) ||
            !game.TryInstantiateBuffEntityImmediate(actor, actor, StatBuff, out var buff)) return false;
        try
        {
            if (!em.HasBuffer<ModifyUnitStatBuff_DOTS>(buff)) return false;
            // Keep the source and its native stat modifier together across saves.
            if (em.HasComponent<PersistenceV2.DontSaveEntity>(buff)) em.RemoveComponent<PersistenceV2.DontSaveEntity>(buff);
            if (!em.HasComponent<LifeTime>(buff)) em.AddComponent<LifeTime>(buff);
            em.SetComponentData(buff, trial.Session ? new LifeTime { Duration = -1, EndAction = LifeTimeEndAction.None }
                : new LifeTime { Duration = (float)WindowSeconds, EndAction = LifeTimeEndAction.Destroy });
            if (!em.HasComponent<BuffCategory>(buff)) em.AddComponent<BuffCategory>(buff);
            var category = em.GetComponentData<BuffCategory>(buff);
            category.Groups |= BuffCategoryFlag.RemoveOnDisconnect;
            em.SetComponentData(buff, category);
            var modifiers = em.GetBuffer<ModifyUnitStatBuff_DOTS>(buff);
            modifiers.Clear();
            modifiers.Add(new ModifyUnitStatBuff_DOTS { StatType = UnitStatType.ResourceYield,
                AttributeCapType = AttributeCapType.Uncapped, ModificationType = ModificationType.Set,
                Value = TestYield, Modifier = 1, Priority = CombatYieldPriority,
                Id = ModificationIDs.Create().NewModificationId() });
            trial.YieldBuff = buff;
            return true;
        }
        finally
        {
            if (trial.YieldBuff == Entity.Null) DestroyUtility.Destroy(em, buff, DestroyDebugReason.TryRemoveBuff);
        }
    }

    private static void CheckWorld(World world)
    {
        if (ownerWorld == world.Pointer) return;
        Active.Clear();
        BorrowedWeaponEffects.Initialize(world);
        impacts = new();
        nextExpiryCheck = 0;
#if CLASSV1_DEV
        Closing.Clear();
        nextFallSample = double.PositiveInfinity;
#endif
        querySystem = IntPtr.Zero;
        ownerWorld = world.Pointer;
    }

    internal static Entity PlayerOwner(EntityManager em, Entity entity)
    {
        for (int depth = 0; depth < 4 && em.Exists(entity); depth++)
        {
            if (em.HasComponent<PlayerCharacter>(entity)) return entity;
            if (!em.HasComponent<EntityOwner>(entity)) break;
            entity = em.GetComponentData<EntityOwner>(entity).Owner;
        }
        return Entity.Null;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(StatChangeSystem), nameof(StatChangeSystem.OnUpdate))]
    private static void BeforeHealthChanges(StatChangeSystem __instance, out List<CombatInventory.HarvestLink>? __state)
    {
        __state = null;
        var world = __instance.World;
        bool hasBags = CombatInventory.HasRegisteredBags(world);
        if (Active.Count == 0 && !impacts.Any && !hasBags) return;
        CheckWorld(world);
        var em = __instance.EntityManager;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        if (querySystem != __instance.Pointer)
        {
            changes = __instance.GetEntityQuery(ComponentType.ReadOnly<StatChangeEvent>());
            querySystem = __instance.Pointer;
        }
        if (changes.IsEmptyIgnoreFilter) return;
        var events = changes.ToEntityArray(Allocator.Temp);
        try
        {
            foreach (var entity in events)
            {
                var hit = em.GetComponentData<StatChangeEvent>(entity);
                if (hit.StatType != StatType.Health || (hit.Change >= 0 && hit.OriginalChange >= 0) ||
                    !em.Exists(hit.Entity) || !em.HasBuffer<YieldResourcesOnDamageTaken>(hit.Entity)) continue;
                var actor = PlayerOwner(em, hit.Source);
                if (actor == Entity.Null) actor = PlayerOwner(em, hit.StatChangeEntity);
                if (actor == Entity.Null) continue;
                if (hasBags) CombatInventory.ReserveForHarvest(em, actor, ref __state);
                Active.TryGetValue(actor, out var trial);
                bool node = IsResourceNode(em, hit.Entity);
                if (node)
                    impacts.Record(hit.Entity, actor, hit.Source, trial is { Session: true, Block: true }, game.ServerTime);
#if CLASSV1_DEV
                if (trial?.TrackYield != true) continue;
                var yields = em.GetBuffer<YieldResourcesOnDamageTaken>(hit.Entity, true);
                if (yields.Length == 0) continue;
                var item = yields[0].ItemType;
                foreach (var yield in yields)
                {
                    if (yield.ItemType.GuidHash != Wood.GuidHash) continue;
                    item = Wood;
                    trial.Hits++;
                    float hp = em.HasComponent<Health>(hit.Entity) ? em.GetComponentData<Health>(hit.Entity).Value : float.NaN;
                    ClassProbe.Events.LogInfo(FormattableString.Invariant(
                        $"HarvestHit actor={actor} target={hit.Entity} block={trial.Block} source={hit.Source} time={game.ServerTime:F3} hpBefore={hp:F1} change={hit.Change:F1} yieldAmount={yield.Amount} takenBefore={yield.AmountTaken} playerYield={ReadYield(em, actor):F3} flags={hit.StatChangeFlags}"));
                    break;
                }
                if (item.GuidHash == Wood.GuidHash || node)
                {
                    trial.LastHit = game.ServerTime;
                    RecordTreeHit(em, game, actor, trial, hit, item);
                }
#endif
            }
        }
        finally { events.Dispose(); }
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(StatChangeSystem), nameof(StatChangeSystem.OnUpdate))]
    private static void AfterHealthChanges(StatChangeSystem __instance, List<CombatInventory.HarvestLink>? __state)
    {
        if (__state != null) CombatInventory.RestoreAfterHarvest(__instance.EntityManager, __state);
    }

    private static string Finish(EntityManager em, ServerGameManager game, Entity actor, Trial trial)
    {
        if (trial.Session && trial.Block) BorrowedWeaponEffects.Leave(em, game, actor);
        BorrowedWeaponEffects.Release(em, trial.SecondaryEffect);
        BorrowedWeaponEffects.Release(em, trial.ThirdEffect);
        if (trial.YieldBuff != Entity.Null && em.Exists(trial.YieldBuff))
            DestroyUtility.Destroy(em, trial.YieldBuff, DestroyDebugReason.TryRemoveBuff);
#if CLASSV1_DEV
        if (trial.TrackYield) return Summarize(em, game, actor, trial);
#endif
        return "";
    }

#if CLASSV1_DEV
    private static string ResetMeasurements(EntityManager em, ServerGameManager game, Entity actor, Trial trial)
    {
        var summary = Summarize(em, game, actor, trial);
        BeginMeasurements(em, game, actor, trial);
        return summary;
    }

    private static void BeginMeasurements(EntityManager em, ServerGameManager game, Entity actor, Trial trial)
    {
        trial.TrackYield = true;
        trial.Started = game.ServerTime;
        trial.Hits = 0;
        trial.Targets.Clear();
        trial.MarkedWood = null;
        trial.Origin = em.GetComponentData<Translation>(actor).Value;
        trial.InitialWood = InventoryWood(em, game, actor) ?? 0;
        trial.InitialGround = GroundWood(em, trial.Origin);
        ClassProbe.Events.LogInfo($"HarvestBegin actor={actor} phase={(trial.Block ? "block" : "baseline")} wood={trial.InitialWood} nearbyGroundWood={trial.InitialGround} buff={trial.YieldBuff}");
    }

    private static string Summarize(EntityManager em, ServerGameManager game, Entity actor, Trial trial)
    {
        int? wood = null;
        string carried = "unavailable";
        if (em.Exists(actor) && InventoryUtilities.TryGetInventoryEntity(em, actor, out var inventory))
        {
            wood = game.GetInventoryItemCount(inventory, Wood);
            carried = (wood.Value - trial.InitialWood).ToString("+0;-0;0");
        }
        int ground = GroundWood(em, trial.Origin);
        int gone = 0;
        foreach (var (target, tree) in trial.Targets)
        {
            if (DeadOrGone(em, target)) gone++;
            if (!tree.Complete)
                SampleTree(em, game, actor, target, tree, "phase-end", game.ServerTime);
        }
        string phase = trial.Block ? "block" : "baseline";
        string summary = $"{phase}: inventory wood {carried}, nearby ground wood {ground - trial.InitialGround:+0;-0;0}, wood hits {trial.Hits}, targets dead/gone {gone}/{trial.Targets.Count}.";
        if (trial.MarkedWood.HasValue)
        {
            bool singleFinal = trial.Hits == trial.MarkedHits + 1 && trial.Targets.Count == 1 && gone == 1;
            string label = singleFinal ? "Final hit" : "Since checkpoint";
            string delta = wood.HasValue ? (wood.Value - trial.MarkedWood.Value).ToString("+0;-0;0") : "unavailable";
            summary += $" {label}: hits {trial.Hits - trial.MarkedHits}, inventory wood {delta}, nearby ground wood {ground - trial.MarkedGround:+0;-0;0}.";
        }
        ClassProbe.Events.LogInfo($"HarvestEnd actor={actor} {summary}");
        return summary;
    }

    private static bool DeadOrGone(EntityManager em, Entity entity) =>
        !em.Exists(entity) || (em.HasComponent<Health>(entity) && em.GetComponentData<Health>(entity).IsDead);

    // Include increases to existing stacks when native pickups merge.
    private static int GroundWood(EntityManager em, float3 origin, float radius = GroundRadius)
        => GroundCount(em, origin, radius, Wood);

    private static int GroundCount(EntityManager em, float3 origin, float radius, PrefabGUID id)
    {
        var query = em.CreateEntityQuery(new ComponentType[] { ComponentType.ReadOnly<ItemPickup>(), ComponentType.ReadOnly<Translation>() });
        try
        {
            var pickups = query.ToEntityArray(Allocator.Temp);
            try
            {
                int amount = 0;
                foreach (var entity in pickups)
                {
                    var item = em.GetComponentData<ItemPickup>(entity);
                    if (item.ItemId.GuidHash == id.GuidHash &&
                        math.distancesq(em.GetComponentData<Translation>(entity).Value, origin) <= radius * radius)
                        amount += item.ItemAmount;
                }
                return amount;
            }
            finally { pickups.Dispose(); }
        }
        finally { query.Dispose(); }
    }
#endif
}
