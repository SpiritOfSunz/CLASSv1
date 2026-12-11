using System;
using System.Diagnostics;
using UnityEngine;

namespace ClassV1.Input;

// Frame intervals include the entire game. The two CPU timers cover only our
// own HUD and weapon presentation code, excluding the native render system.
internal static class GameplayFrameTiming
{
    private static IntPtr world;
    private static bool combat;
    private static double start, last, worst;
    private static int frames, samples, overrides;
    private static long hudTicks, visualTicks;

    internal static void HudElapsed(long stamp) => hudTicks += Stopwatch.GetTimestamp() - stamp;

    internal static void VisualElapsed(long stamp, bool sampled, int writes)
    {
        visualTicks += Stopwatch.GetTimestamp() - stamp;
        if (sampled) samples++;
        overrides += writes;
    }

    internal static void Frame(double now)
    {
        var current = CombatHotbar.CurrentWorld;
        if (current == null || !Application.isFocused) { world = IntPtr.Zero; return; }
        bool mode = CombatHotbar.InCombat;
        if (world != current.Pointer || mode != combat)
        {
            world = current.Pointer;
            combat = mode;
            Reset(now);
            return;
        }
        frames++;
        worst = Math.Max(worst, now - last);
        last = now;
        double seconds = now - start;
        if (seconds < 8) return;
        double ms = 1000d / frames / Stopwatch.Frequency;
        ProbeInput.Events.LogInfo(FormattableString.Invariant($"FrameTiming {(combat ? "Combat" : "Harvest")} fps={frames / seconds:F1} meanMs={seconds * 1000 / frames:F2} worstMs={worst * 1000:F2} modHudMsPerFrame={hudTicks * ms:F3} modVisualMsPerFrame={visualTicks * ms:F3} visualSamples={samples} renderOverrides={overrides}"));
        Reset(now);
    }

    private static void Reset(double now)
    {
        start = last = now;
        worst = 0;
        frames = samples = overrides = 0;
        hudTicks = visualTicks = 0;
    }
}
