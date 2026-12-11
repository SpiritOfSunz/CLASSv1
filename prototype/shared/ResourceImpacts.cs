using System.Collections.Generic;

namespace ClassV1;

// Dead.Killer and Dead.KillerSource identify the actual finisher even if several
// players damaged a node in one tick. Keep the impact mode through deferred death processing.
internal sealed class ResourceImpacts<T> where T : struct
{
    private const double Retention = 5;
    private readonly Dictionary<(T Node, T Actor, T Source), double> combat = new();
    private readonly Queue<((T Node, T Actor, T Source) Key, double Time)> expiry = new();
    internal bool Any => combat.Count != 0;

    internal void Record(T node, T actor, T source, bool inCombat, double now)
    {
        RecordKey((node, actor, source), inCombat, now);
        // Native deaths without a source can still name the killer. In that case
        // only the latest damage by that killer on this node is relevant.
        if (!EqualityComparer<T>.Default.Equals(source, default)) RecordKey((node, actor, default), inCombat, now);
    }

    private void RecordKey((T Node, T Actor, T Source) key, bool inCombat, double now)
    {
        if (!inCombat) { combat.Remove(key); return; }
        combat[key] = now;
        expiry.Enqueue((key, now));
    }

    internal bool WasCombat(T node, T killer, T source, double deathTime) =>
        !EqualityComparer<T>.Default.Equals(killer, default) && combat.TryGetValue((node, killer, source), out var hit) &&
        deathTime >= hit && deathTime - hit <= Retention;

    internal void Prune(double now)
    {
        while (expiry.TryPeek(out var entry) && now - entry.Time > Retention)
        {
            expiry.Dequeue();
            if (combat.TryGetValue(entry.Key, out var latest) && latest == entry.Time) combat.Remove(entry.Key);
        }
    }
}
