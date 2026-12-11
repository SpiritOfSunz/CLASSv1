using System;

namespace ClassV1.Input;

internal sealed class HudCountdown
{
    private CooldownSnapshot? last;
    private double localDeadline;

    public bool Synchronized => last.HasValue;
    public bool CanRecast => last?.CanRecast ?? false;
    public double Duration => last?.Duration ?? 0;

    public bool Accept(CooldownSnapshot snapshot, double localNow)
    {
        if (last is { } previous && snapshot.SentAt < previous.SentAt) return false;
        double deadline = localNow + snapshot.Remaining(snapshot.SentAt);
        // A retry or resync for the same cast must never add network delay to its countdown.
        localDeadline = last?.EndsAt == snapshot.EndsAt ? Math.Min(localDeadline, deadline) : deadline;
        last = snapshot;
        return true;
    }

    public double Remaining(double localNow) => Math.Max(0, localDeadline - localNow);
}
