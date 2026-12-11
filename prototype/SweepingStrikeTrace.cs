using System;
using ProjectM;
using Unity.Entities;
using Unity.Transforms;

namespace ClassV1.Probe;

// Follow a contacted target briefly so native and borrowed casts can be compared
// at the moment the launch effect ends, before ordinary movement obscures it.
internal sealed class SweepingStrikeTrace
{
    private const int LaunchBuff = -507579629;
    internal readonly Entity Actor, Target;
    private readonly double hitTime;
    private bool launchSeen;

    internal SweepingStrikeTrace(Entity actor, Entity target, double time)
    {
        Actor = actor;
        Target = target;
        hitTime = time;
    }

    internal bool Sample(EntityManager em, double now, bool first = false)
    {
        if (!em.Exists(Actor) || !em.Exists(Target)) return false;
        bool launching = false;
        if (em.HasBuffer<BuffBuffer>(Target))
            foreach (var buff in em.GetBuffer<BuffBuffer>(Target, true))
                if (buff.PrefabGuid.GuidHash == LaunchBuff) { launching = true; break; }

        bool ended = launchSeen && !launching;
        bool expired = now - hitTime >= 2;
        if (first || launching != launchSeen || expired)
        {
            string phase = ended ? "launch-ended" : expired ? "window-ended" :
                launching ? "launch-observed" : "contact";
            ClassProbe.Events.LogInfo(FormattableString.Invariant(
                $"SweepPosition time={now:F4} sinceHit={now-hitTime:F4} actor={Actor.Index}:{Actor.Version} target={Target.Index}:{Target.Version} phase={phase} launchActive={launching} actorXYZ={Position(em, Actor)} targetXYZ={Position(em, Target)}"));
        }
        launchSeen = launching;
        return !ended && !expired;
    }

    internal static string Position(EntityManager em, Entity entity)
    {
        if (!em.HasComponent<Translation>(entity)) return "unknown";
        var p = em.GetComponentData<Translation>(entity).Value;
        return FormattableString.Invariant($"{p.x:F2},{p.y:F2},{p.z:F2}");
    }
}
