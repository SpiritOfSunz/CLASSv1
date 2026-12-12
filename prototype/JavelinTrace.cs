using System;
using ProjectM;
using ProjectM.Scripting;
using Stunlock.Core;
using Unity.Entities;

namespace ClassV1.Probe;

// Read the native Q slot and caster buffs during a single throw. Only changes
// are logged, plus a position sample after a confirmed recast.
internal sealed class JavelinTrace
{
    internal const int Throw = 89236731, Recast = 210529811, RecastBuff = -1193660016;
#if CLASSV1_DEV
    internal const double Duration = 12;
    internal readonly Entity Actor;
    internal readonly int Held;
    internal readonly double Started;
    private double recastTime = double.NaN;
    private bool sampledDash;
    private (int Group, bool RecastBuff, bool DashBuff, bool Ready)? previous;

    internal JavelinTrace(Entity actor, int held, double started)
    {
        Actor = actor;
        Held = held;
        Started = started;
    }

    internal void RecordCast(EntityManager em, int group, double time)
    {
        if (group == Recast) recastTime = time;
        ClassProbe.Events.LogInfo(FormattableString.Invariant(
            $"JavelinCast time={time:F4} traceStart={Started:F4} group={group} actor={Actor.Index}:{Actor.Version} held={Held} actorXYZ={SweepingStrikeTrace.Position(em, Actor)}"));
    }

    internal bool Sample(EntityManager em, ServerGameManager game, double now)
    {
        if (now - Started > Duration || !em.Exists(Actor) || ClassProbe.HeldItem(em, Actor) != Held) return false;
        var slot = game.GetAbilityGroup(Actor, 1);
        int group = em.Exists(slot) && em.HasComponent<PrefabGUID>(slot) ? em.GetComponentData<PrefabGUID>(slot).GuidHash : 0;
        bool recast = false, dash = false;
        if (em.HasBuffer<BuffBuffer>(Actor))
            foreach (var buff in em.GetBuffer<BuffBuffer>(Actor, true))
            {
                recast |= buff.PrefabGuid.GuidHash == RecastBuff;
                dash |= buff.PrefabGuid.GuidHash == -687991518;
            }
        var id = new PrefabGUID(Throw);
        float cooldown = game.GetAbilityGroup(Actor, id) == Entity.Null ? float.NaN : game.GetAbilityGroupCooldown(Actor, id);
        var state = (group, recast, dash, group == Throw && cooldown <= 0);
        bool sampleDash = !sampledDash && now - recastTime >= 1;
        if (state != previous || sampleDash)
        {
            ClassProbe.Events.LogInfo(FormattableString.Invariant(
                $"JavelinState time={now:F4} traceStart={Started:F4} actor={Actor.Index}:{Actor.Version} qGroup={group} recastBuff={recast} dashBuff={dash} cooldown={cooldown:F3} dashSample={sampleDash} actorXYZ={SweepingStrikeTrace.Position(em, Actor)}"));
            previous = state;
            if (sampleDash) sampledDash = true;
        }
        return true;
    }

    internal static bool KnownDamageSource(int id) =>
        id is -513489536 or -1623070578 or 1080492267 or 469216240 or 827866403 or -687991518;
#endif
}
