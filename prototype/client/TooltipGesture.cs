namespace ClassV1.Input;

internal struct TooltipGesture
{
    private bool pressed, pinned, previousDown;
    private double since;
    internal bool Expanded => pressed || pinned;
    internal void Toggle() { pinned = !Expanded; pressed = previousDown = false; }

    internal void Sample(bool held, bool downEdge, double now)
    {
        bool newPress = downEdge && !previousDown;
        previousDown = downEdge;
        if (!pressed && (newPress || held)) { pressed = true; since = now; }
        if (!pressed || held) return;
        if (now - since < .30) pinned = !pinned;
        pressed = false;
    }
}
