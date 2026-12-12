using System;
using UnityEngine;

namespace ClassV1.Input;

public sealed class HudTicker : MonoBehaviour
{
    public HudTicker(IntPtr pointer) : base(pointer) { }

    public void Update()
    {
#if CLASSV1_DEV
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        StrikeBindingMenu.PollCapture();
        AdvancedTooltipInput.Sample();
        CooldownHud.Tick(Time.realtimeSinceStartupAsDouble);
#if CLASSV1_DEV
        GameplayFrameTiming.HudElapsed(start);
#endif
    }

    public void LateUpdate()
    {
        double now = Time.realtimeSinceStartupAsDouble;
#if CLASSV1_DEV
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        LocalClassNameplate.Paint(now);
#if CLASSV1_DEV
        GameplayFrameTiming.HudElapsed(start);
        GameplayFrameTiming.Frame(now);
#endif
    }
}
