using System;
using UnityEngine;

namespace ClassV1.Input;

public sealed class HudTicker : MonoBehaviour
{
    public HudTicker(IntPtr pointer) : base(pointer) { }

    public void Update()
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        StrikeBindingMenu.PollCapture();
        AdvancedTooltipInput.Sample();
        CooldownHud.Tick(Time.realtimeSinceStartupAsDouble);
        GameplayFrameTiming.HudElapsed(start);
    }

    public void LateUpdate()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        LocalClassNameplate.Paint(now);
        GameplayFrameTiming.HudElapsed(start);
        GameplayFrameTiming.Frame(now);
    }
}
