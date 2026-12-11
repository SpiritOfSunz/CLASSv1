using System;
using System.Collections.Generic;
using ProjectM;
using Unity.Entities;

namespace ClassV1.Probe;

// Observe only living units actually hit by the ambush. A buff visible in the
// first sample may already have been present before the hit.
internal sealed class AmbushControlTrace
{
    internal const double Duration = 6;
    internal readonly Entity Target;
    private readonly double hitTime;
    private Dictionary<Entity, int> previous = new(), current = new();

    internal AmbushControlTrace(Entity target, double hitTime)
    {
        Target = target;
        this.hitTime = hitTime;
    }

    internal bool Sample(EntityManager em, double now, bool initial = false)
    {
        if (!em.Exists(Target) || !em.HasComponent<Health>(Target) || em.GetComponentData<Health>(Target).IsDead)
        {
            Log(now, "target-lost-or-dead");
            return false;
        }
        if (em.HasBuffer<BuffBuffer>(Target))
        {
            foreach (var buff in em.GetBuffer<BuffBuffer>(Target, true))
            {
                var entity = buff.Entity;
                if (!em.Exists(entity)) continue;
                int id = buff.PrefabGuid.GuidHash;
                current[entity] = id;
                if (previous.ContainsKey(entity)) continue;
                var category = em.HasComponent<BuffCategory>(entity) ? em.GetComponentData<BuffCategory>(entity).Groups : 0;
                long flags = em.HasComponent<BuffModificationFlagData>(entity)
                    ? em.GetComponentData<BuffModificationFlagData>(entity).ModificationTypes : 0;
                Log(now, initial ? "present-at-hit" : "added", entity, id, $" category={category} flags={flags}");
            }
        }
        foreach (var prior in previous)
            if (!current.ContainsKey(prior.Key)) Log(now, "removed", prior.Key, prior.Value);
        (current, previous) = (previous, current);
        current.Clear();
        if (now < hitTime + Duration) return true;
        Log(now, "window-ended");
        return false;
    }

    private void Log(double now, string state, Entity buff = default, int id = 0, string details = "")
    {
        ClassProbe.Events.LogInfo(FormattableString.Invariant(
            $"AmbushControl time={now:F4} elapsed={now-hitTime:F4} target={Target.Index}:{Target.Version} state={state} buff={id} instance={buff.Index}:{buff.Version}{details}"));
    }
}
