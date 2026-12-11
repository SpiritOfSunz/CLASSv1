using System;
using System.Collections.Generic;
using HarmonyLib;
using ProjectM;
using ProjectM.Gameplay.Systems;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Collections;
using Unity.Entities;

namespace ClassV1.Probe;

// Read-only observations from the private test world. The native and borrowed
// paths use the same instrumentation; no damage, cast, or equipment data is written.
[HarmonyPatch]
internal static class SlasherComparison
{
    private sealed class Swing
    {
        public Entity Actor;
        public Entity Group;
        public int Held, Step;
        public double Started;
        public bool SawCast;
        public bool LoggedOpenGate;
    }

    private static readonly List<Swing> Recovering = new();
    private static readonly List<AmbushControlTrace> AmbushTargets = new();
    private static readonly List<SweepingStrikeTrace> SweepTargets = new();
    private static readonly List<JavelinTrace> Javelins = new();
    private static readonly List<(Entity Actor, double Started, int Held)> SweepCasts = new();
    private static readonly List<(Entity Actor, Entity Target, double Hit)> TendonTargets = new();
    private static IntPtr ownerWorld;
    private static EntityQuery healthEvents;
    private static IntPtr querySystem;
    private static double hitsUntil;
    private const int CamouflageHit = -1816671929;
    private const int SweepHit = 2001009132, SweepMelee = 438453495;
    private const int TendonSwingHit = -1991287544;

    internal static void WatchJavelin(World world, AbilityCastStartedEvent cast, int group, int held)
    {
        OpenHitWindow(world, JavelinTrace.Duration);
        var trace = Javelins.Find(item => item.Actor == cast.Character);
        if (group == JavelinTrace.Throw || trace == null)
        {
            if (trace != null) Javelins.Remove(trace);
            trace = new JavelinTrace(cast.Character, held, cast.Time);
            Javelins.Add(trace);
        }
        trace.RecordCast(world.EntityManager, group, cast.Time);
    }

    internal static void WatchSweepingStrike(World world, AbilityCastStartedEvent cast, int held)
    {
        OpenHitWindow(world, 3);
        SweepCasts.Add((cast.Character, cast.Time, held));
        var em = world.EntityManager;
        ClassProbe.Events.LogInfo(FormattableString.Invariant(
            $"SweepStarted time={cast.Time:F4} actor={cast.Character.Index}:{cast.Character.Version} held={held} actorXYZ={SweepingStrikeTrace.Position(em, cast.Character)}"));
        for (int i = TendonTargets.Count - 1; i >= 0; i--)
        {
            var hit = TendonTargets[i];
            if (hit.Actor != cast.Character) continue;
            if (held == ClassProbe.IronReaper && cast.Time - hit.Hit <= 3 && em.Exists(hit.Target))
                ClassProbe.Events.LogInfo(FormattableString.Invariant(
                    $"TendonTargetAtSweep time={cast.Time:F4} sinceQHit={cast.Time-hit.Hit:F4} actor={hit.Actor.Index}:{hit.Actor.Version} target={hit.Target.Index}:{hit.Target.Version} targetXYZ={SweepingStrikeTrace.Position(em, hit.Target)}"));
            TendonTargets.RemoveAt(i);
        }
    }

    internal static void EndPrevious(Entity actor)
    {
        for (int i = Recovering.Count - 1; i >= 0; i--)
            if (Recovering[i].Actor == actor) Recovering.RemoveAt(i);
    }

    internal static void WatchOpeningSkill(World world, int group, int held)
    {
        if (group == ClassProbe.Camouflage || group == ClassProbe.Ambush)
            OpenHitWindow(world, group == ClassProbe.Camouflage ? 8 : 3);
        else if (group == ClassProbe.TendonSwing && held == ClassProbe.IronReaper)
            OpenHitWindow(world, 3);
    }

    private static void OpenHitWindow(World world, double seconds)
    {
        if (ownerWorld != world.Pointer)
        {
            Recovering.Clear();
            AmbushTargets.Clear();
            SweepTargets.Clear();
            SweepCasts.Clear();
            TendonTargets.Clear();
            Javelins.Clear();
            ownerWorld = world.Pointer;
            hitsUntil = 0;
        }
        double now = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager().ServerTime;
        hitsUntil = Math.Max(hitsUntil, now + seconds);
    }

    internal static void OnSwing(World world, AbilityCastStartedEvent cast, int held, int step)
    {
        OpenHitWindow(world, 3);
        var swing = new Swing { Actor = cast.Character, Group = cast.AbilityGroup, Held = held, Step = step, Started = cast.Time };
        Recovering.Add(swing);
        var em = world.EntityManager;
        if (em.HasComponent<AbilityBar_Shared>(cast.Character))
            ObserveBar(em, swing, em.GetComponentData<AbilityBar_Shared>(cast.Character));
    }

    private static void ObserveBar(EntityManager em, Swing swing, AbilityBar_Shared bar)
    {
        // A start event may arrive before the bar reflects that step. Do not assign
        // the preceding attack's durations to the new swing.
        if (swing.SawCast || bar.CastGroupPrefabGuid.GuidHash != ClassProbe.SlasherPrimary ||
            bar.CastAbilityPrefabGuid.GuidHash != swing.Step ||
            !(bar.IsCasting() || bar.IsPostCasting(swing.Started))) return;
        swing.SawCast = true;
        float power = em.HasComponent<UnitStats>(swing.Actor)
            ? em.GetComponentData<UnitStats>(swing.Actor).PhysicalPower._Value : float.NaN;
        ClassProbe.Events.LogInfo(FormattableString.Invariant(
            $"SlasherTiming start={swing.Started:F4} barStart={bar.CastStartTime:F4} actor={swing.Actor.Index} held={swing.Held} step={swing.Step} cast={bar.CastTime:F4} post={bar.PostCastTime:F4} attackSpeed={bar.PrimaryAttackSpeed._Value:F4} power={power:F3}"));
    }

    internal static void SampleRecovery(World world)
    {
        if ((Recovering.Count == 0 && AmbushTargets.Count == 0 && SweepTargets.Count == 0 && SweepCasts.Count == 0 && TendonTargets.Count == 0 && Javelins.Count == 0) || ownerWorld != world.Pointer) return;
        var game = world.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager();
        double now = game.ServerTime;
        var em = world.EntityManager;
        for (int i = TendonTargets.Count - 1; i >= 0; i--)
            if (now - TendonTargets[i].Hit > 3) TendonTargets.RemoveAt(i);
        for (int i = Javelins.Count - 1; i >= 0; i--)
            if (!Javelins[i].Sample(em, game, now)) Javelins.RemoveAt(i);
        // Use the same fixed observation time for hits and misses. The player
        // stands still for the miss so ordinary movement does not enter the sample.
        for (int i = SweepCasts.Count - 1; i >= 0; i--)
        {
            var cast = SweepCasts[i];
            if (now - cast.Started < 0.8) continue;
            if (em.Exists(cast.Actor))
                ClassProbe.Events.LogInfo(FormattableString.Invariant(
                    $"SweepTravel start={cast.Started:F4} elapsed={now-cast.Started:F4} actor={cast.Actor.Index}:{cast.Actor.Version} heldAtStart={cast.Held} actorXYZ={SweepingStrikeTrace.Position(em, cast.Actor)}"));
            SweepCasts.RemoveAt(i);
        }
        for (int i = SweepTargets.Count - 1; i >= 0; i--)
            if (!SweepTargets[i].Sample(em, now)) SweepTargets.RemoveAt(i);
        for (int i = AmbushTargets.Count - 1; i >= 0; i--)
            if (!AmbushTargets[i].Sample(em, now)) AmbushTargets.RemoveAt(i);
        for (int i = Recovering.Count - 1; i >= 0; i--)
        {
            var swing = Recovering[i];
            if (now - swing.Started > 3 || !em.Exists(swing.Actor) || !em.HasComponent<AbilityBar_Shared>(swing.Actor) ||
                ClassProbe.HeldItem(em, swing.Actor) != swing.Held)
            {
                Recovering.RemoveAt(i);
                continue;
            }
            var bar = em.GetComponentData<AbilityBar_Shared>(swing.Actor);
            ObserveBar(em, swing, bar);
            if (!swing.LoggedOpenGate && swing.SawCast && SeparateKey.CanStart(em, swing.Actor, now))
            {
                ClassProbe.Events.LogInfo(FormattableString.Invariant(
                    $"SlasherGateOpen time={now:F4} start={swing.Started:F4} actor={swing.Actor.Index} held={swing.Held} step={swing.Step}"));
                swing.LoggedOpenGate = true;
            }
            // Only follow the finisher beyond its normal recovery, until the next
            // cast replaces it or the short observation window expires.
            const int slasherFinisher = -553275783;
            if (swing.Step == slasherFinisher && now - swing.Started <= 1.25)
            {
                var id = new PrefabGUID(ClassProbe.SlasherPrimary);
                var mapped = game.GetAbilityGroup(swing.Actor, id);
                float remaining = mapped == Entity.Null ? float.NaN : game.GetAbilityGroupCooldown(swing.Actor, id);
                var group = swing.Group;
                bool exists = em.Exists(group);
                double cooldownEnd = exists && em.HasComponent<AbilityCooldownState>(group)
                    ? em.GetComponentData<AbilityCooldownState>(group).CooldownEndTime : double.NaN;
                double resetTime = exists && em.HasComponent<AbilityGroupResetComboState>(group)
                    ? em.GetComponentData<AbilityGroupResetComboState>(group).ComboResetTime : double.NaN;
                int index = exists && em.HasComponent<AbilityGroupComboState>(group)
                    ? em.GetComponentData<AbilityGroupComboState>(group).ComboIndex : -1;
                ClassProbe.Events.LogInfo(FormattableString.Invariant(
                    $"SlasherFinisher time={now:F4} start={swing.Started:F4} actor={swing.Actor.Index} held={swing.Held} mappedGroup={mapped.Index}:{mapped.Version} castGroup={group.Index}:{group.Version} remaining={remaining:F4} castGroupCooldownEnd={cooldownEnd:F4} comboResetTime={resetTime:F4} comboIndex={index} globalCooldown={bar.GlobalCooldown:F4}"));
            }
            else if (swing.LoggedOpenGate) Recovering.RemoveAt(i);
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(StatChangeSystem), nameof(StatChangeSystem.OnUpdate))]
    private static void ReadHits(StatChangeSystem __instance)
    {
        if (ownerWorld != __instance.World.Pointer) return;
        double time = __instance.World.GetExistingSystemManaged<ServerScriptMapper>().GetServerGameManager().ServerTime;
        if (time > hitsUntil) return;
        var em = __instance.EntityManager;
        var contacts = __instance._DamageTakenEventQuery;
        if (!contacts.IsEmptyIgnoreFilter)
        {
            var hits = contacts.ToComponentDataArray<DamageTakenEvent>(Allocator.Temp);
            try
            {
                foreach (var hit in hits)
                {
                    int source = Prefab(em, hit.Source);
                    if (source is SweepHit or SweepMelee)
                    {
                        WatchSweepTarget(em, PlayerOwner(em, hit.Source), hit.Entity, time);
                        continue;
                    }
                    int step = HitStep(source);
                    if (step == 0) continue;
                    var actor = PlayerOwner(em, hit.Source);
                    if (actor == Entity.Null) continue;
                    ClassProbe.Events.LogInfo(FormattableString.Invariant(
                        $"SlasherContact time={time:F4} actor={actor.Index} heldOnHit={ClassProbe.HeldItem(em, actor)} hitStep={step} target={hit.Entity.Index}:{hit.Entity.Version} targetPrefab={Prefab(em, hit.Entity)}"));
                }
            }
            finally { hits.Dispose(); }
        }
        if (querySystem != __instance.Pointer)
        {
            // Owned and released by the game's system on world teardown.
            healthEvents = __instance.GetEntityQuery(ComponentType.ReadOnly<StatChangeEvent>());
            querySystem = __instance.Pointer;
        }
        if (healthEvents.IsEmptyIgnoreFilter) return;
        var rows = healthEvents.ToComponentDataArray<StatChangeEvent>(Allocator.Temp);
        try
        {
            foreach (var hit in rows)
            {
                if (hit.StatType != StatType.Health || (hit.Change >= 0 && hit.OriginalChange >= 0)) continue;
                int source = Prefab(em, hit.Source);
                int effect = Prefab(em, hit.StatChangeEntity);
                foreach (var watched in AmbushTargets)
                {
                    if (watched.Target != hit.Entity) continue;
                    ClassProbe.Events.LogInfo(FormattableString.Invariant(
                        $"AmbushFollowupHealth time={time:F4} target={hit.Entity.Index}:{hit.Entity.Version} source={source} effect={effect} delta={hit.Change:F3}"));
                    break;
                }
                int step = HitStep(source);
                if (step == 0) step = HitStep(effect);
                bool primary = (hit.StatChangeFlags & (int)StatChangeFlag.PrimaryAttack) != 0;
                bool ambush = source == CamouflageHit || effect == CamouflageHit;
                bool sweep = source is SweepHit or SweepMelee || effect is SweepHit or SweepMelee;
                bool tendon = source == TendonSwingHit || effect == TendonSwingHit;
                bool otherDamage = step == 0 && !primary && !ambush && !sweep && !tendon;
                if (otherDamage && Javelins.Count == 0) continue;
                var actor = PlayerOwner(em, hit.Source);
                if (actor == Entity.Null) actor = PlayerOwner(em, hit.StatChangeEntity);
                if (actor == Entity.Null) continue;
                int held = ClassProbe.HeldItem(em, actor);
                foreach (var trace in Javelins)
                {
                    if (trace.Actor != actor || trace.Held != held || time - trace.Started > JavelinTrace.Duration) continue;
                    bool known = JavelinTrace.KnownDamageSource(source) || JavelinTrace.KnownDamageSource(effect);
                    ClassProbe.Events.LogInfo(FormattableString.Invariant(
                        $"JavelinWindowHealth time={time:F4} traceStart={trace.Started:F4} actor={actor.Index}:{actor.Version} target={hit.Entity.Index}:{hit.Entity.Version} targetPrefab={Prefab(em, hit.Entity)} source={source} effect={effect} knownJavelinSource={known} delta={hit.Change:F3} original={hit.OriginalChange:F3} flags={hit.StatChangeFlags}"));
                    break;
                }
                if (otherDamage) continue;
                if (sweep)
                {
                    if (held is not (ClassProbe.IronReaper or ClassProbe.IronTwinblade)) continue;
                    WatchSweepTarget(em, actor, hit.Entity, time);
                }
                else if (held != ClassProbe.IronReaper && held != ClassProbe.IronSlashers) continue;
                if (tendon && held == ClassProbe.IronReaper && em.Exists(hit.Entity) && em.HasComponent<UnitStats>(hit.Entity))
                {
                    TendonTargets.Add((actor, hit.Entity, time));
                    ClassProbe.Events.LogInfo(FormattableString.Invariant(
                        $"TendonContact time={time:F4} actor={actor.Index}:{actor.Version} target={hit.Entity.Index}:{hit.Entity.Version} actorXYZ={SweepingStrikeTrace.Position(em, actor)} targetXYZ={SweepingStrikeTrace.Position(em, hit.Entity)}"));
                }
                bool crit = (hit.StatChangeFlags & (int)StatChangeFlag.IsCritical) != 0;
                string eventName = sweep ? "SweepHealth" : tendon ? "TendonSwingHealth" : ambush ? "CamouflageHealth" : "PrimaryHealth";
                ClassProbe.Events.LogInfo(FormattableString.Invariant(
                    $"{eventName} time={time:F4} actor={actor.Index} heldOnHit={held} hitStep={step} source={source} effect={effect} target={hit.Entity.Index}:{hit.Entity.Version} targetPrefab={Prefab(em, hit.Entity)} delta={hit.Change:F3} original={hit.OriginalChange:F3} critical={crit} flags={hit.StatChangeFlags}"));
                if (ambush && em.Exists(hit.Entity) && em.HasComponent<Health>(hit.Entity))
                {
                    for (int i = AmbushTargets.Count - 1; i >= 0; i--)
                        if (AmbushTargets[i].Target == hit.Entity) AmbushTargets.RemoveAt(i);
                    var trace = new AmbushControlTrace(hit.Entity, time);
                    if (trace.Sample(em, time, initial: true))
                    {
                        AmbushTargets.Add(trace);
                        hitsUntil = Math.Max(hitsUntil, time + AmbushControlTrace.Duration);
                    }
                }
            }
        }
        finally { rows.Dispose(); }
    }

    private static void WatchSweepTarget(EntityManager em, Entity actor, Entity target, double time)
    {
        if (actor == Entity.Null || !em.Exists(target) || !em.HasComponent<Health>(target)) return;
        foreach (var watched in SweepTargets)
            if (watched.Actor == actor && watched.Target == target) return;
        var trace = new SweepingStrikeTrace(actor, target, time);
        if (trace.Sample(em, time, first: true)) SweepTargets.Add(trace);
    }

    private static int Prefab(EntityManager em, Entity entity) =>
        em.Exists(entity) && em.HasComponent<PrefabGUID>(entity) ? em.GetComponentData<PrefabGUID>(entity).GuidHash : 0;

    // AB_Vampire_Slashers_Primary_MeleeAttack_Hit01, Hit02 and Hit03.
    private static int HitStep(int prefab) => prefab switch { 575476860 => 1, -916190530 => 2, -130408903 => 3, _ => 0 };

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
}
