using System;

namespace ClassV1.Input;

internal struct HudRowLift
{
    private float nativeY, lastY;
    private bool applied;

    internal float Position(float currentY, float lift)
    {
        // A native layout rebuild can replace our last position between frames.
        if (!applied || Math.Abs(currentY - lastY) > .01f) nativeY = currentY;
        applied = lift > 0;
        lastY = nativeY + lift;
        return lastY;
    }
}
